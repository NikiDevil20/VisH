using System.IO;
using Serilog;
using VisH.Model.Enums;
using VisH.Model.GeneralUtils;

namespace VisH.Model.Workflow;

public sealed record WorkflowLaunchResult(
    string MoleculeName,
    string WorkflowId,
    WorkflowState State,
    string? Error,
    string? WorkflowFolderName = null);

public sealed class WorkflowExecutionService
{
    private readonly GaussianWorkflowRuntime _runtime;
    private readonly WorkflowPlanBuilderRegistry _planBuilders;
    private readonly WorkflowFolderAllocator _folderAllocator;
    private readonly string _calculationsRoot;
    private readonly Dictionary<string, WorkflowManager> _activeManagers = new();
    private bool _isRefreshing;

    public WorkflowExecutionService(
        GaussianWorkflowRuntime runtime,
        WorkflowPlanBuilderRegistry planBuilders,
        string? calculationsRoot = null)
    {
        _runtime = runtime;
        _planBuilders = planBuilders;
        _calculationsRoot = calculationsRoot ?? Config.Load().LocalRechnungenPath;
        _folderAllocator = new WorkflowFolderAllocator(_calculationsRoot);
        LoadPersistedWorkflows();
    }

    public IReadOnlyList<WorkflowLaunchResult> Start(WorkflowLaunchRequest request)
    {
        var results = new List<WorkflowLaunchResult>(request.Molecules.Count);
        foreach (var molecule in request.Molecules)
        {
            var workflowId =
                $"{request.WorkflowType.ToString().ToLowerInvariant()}-{Guid.NewGuid():N}";
            string? workflowFolderName = null;
            try
            {
                var plan = _planBuilders.Build(workflowId, request, molecule);
                var workflowFolder = _folderAllocator.CreateNext(
                    molecule.Name,
                    request.WorkflowType.ToString());
                workflowFolderName = workflowFolder.Name;
                plan.Workflow.MoleculeName = molecule.Name;
                plan.Workflow.WorkflowFolderName = workflowFolder.Name;
                plan = plan with { WorkflowDirectoryPath = workflowFolder.Path };

                var manager = _runtime.CreateManager(plan);
                var workflow = manager.Create(plan.Workflow);
                workflow = manager.Start(workflow);
                _activeManagers[workflow.WorkflowId] = manager;
                results.Add(new WorkflowLaunchResult(
                    molecule.Name,
                    workflow.WorkflowId,
                    workflow.State,
                    workflow.Nodes.FirstOrDefault(node =>
                        node.State == WorkflowNodeState.Failed)?.Error,
                    workflowFolder.Name));
            }
            catch (Exception exception) when (
                exception is ArgumentException or InvalidOperationException or
                    NotSupportedException or IOException or UnauthorizedAccessException or
                    Renci.SshNet.Common.SshException or System.Net.Sockets.SocketException)
            {
                Log.Error(
                    exception,
                    "Could not start workflow for molecule {MoleculeName}.",
                    molecule.Name);
                results.Add(new WorkflowLaunchResult(
                    molecule.Name,
                    workflowId,
                    WorkflowState.Failed,
                    exception.Message,
                    workflowFolderName));
            }
        }

        return results;
    }

    public void RefreshActive()
    {
        if (_isRefreshing)
            return;

        _isRefreshing = true;
        try
        {
            foreach (var (workflowId, manager) in _activeManagers.ToArray())
            {
                var workflow = manager.Refresh(workflowId);
                if ((workflow.State is WorkflowState.Successful or WorkflowState.Failed) &&
                    !HasPendingResultCollection(workflow))
                {
                    _activeManagers.Remove(workflowId);
                }
            }
        }
        finally
        {
            _isRefreshing = false;
        }
    }

    public void RefreshLocalResults()
    {
        if (_isRefreshing || !Directory.Exists(_calculationsRoot))
            return;

        _isRefreshing = true;
        try
        {
            foreach (var moleculeDirectory in Directory.EnumerateDirectories(_calculationsRoot))
            {
                if (string.Equals(
                        Path.GetFileName(moleculeDirectory),
                        "AlteRechnungen",
                        StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                foreach (var workflowDirectory in Directory.EnumerateDirectories(moleculeDirectory))
                {
                    var manifestPath = Path.Combine(workflowDirectory, "workflow.json");
                    if (!File.Exists(manifestPath))
                        continue;

                    var repository = new JsonWorkflowRepository(workflowDirectory, "workflow.json");
                    var workflow = repository.Load();
                    var processingNodes = workflow.Nodes
                        .Where(node => node.Kind == WorkflowNodeKind.Processing)
                        .ToArray();
                    if (workflow.State == WorkflowState.Successful ||
                        processingNodes.Length == 0 ||
                        processingNodes.All(node => node.State == WorkflowNodeState.Successful) ||
                        !_runtime.PrepareLocalCalculationResults(workflow))
                    {
                        continue;
                    }

                    var manager = _activeManagers.TryGetValue(workflow.WorkflowId, out var activeManager)
                        ? activeManager
                        : _runtime.CreateManagerForRecovery(workflowDirectory);
                    var refreshed = manager.RefreshFromLocalResults(workflow.WorkflowId);
                    if ((refreshed.State is WorkflowState.Successful or WorkflowState.Failed) &&
                        !HasPendingResultCollection(refreshed))
                    {
                        _activeManagers.Remove(workflow.WorkflowId);
                    }
                    else
                    {
                        _activeManagers[workflow.WorkflowId] = manager;
                    }
                }
            }
        }
        finally
        {
            _isRefreshing = false;
        }
    }

    private void LoadPersistedWorkflows()
    {
        if (!Directory.Exists(_calculationsRoot))
            return;

        foreach (var moleculeDirectory in Directory.EnumerateDirectories(_calculationsRoot))
        {
            if (string.Equals(
                    Path.GetFileName(moleculeDirectory),
                    "AlteRechnungen",
                    StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            foreach (var workflowDirectory in Directory.EnumerateDirectories(moleculeDirectory))
            {
                if (!File.Exists(Path.Combine(workflowDirectory, "workflow.json")))
                    continue;

                var repository = new JsonWorkflowRepository(
                    workflowDirectory,
                    "workflow.json");
                var workflow = repository.Load();
                if ((workflow.State is WorkflowState.Successful or WorkflowState.Failed) &&
                    !HasPendingResultCollection(workflow))
                {
                    continue;
                }

                _activeManagers[workflow.WorkflowId] =
                    _runtime.CreateManagerForRecovery(workflowDirectory);
            }
        }
    }

    private static bool HasPendingResultCollection(CalculationWorkflow workflow) =>
        workflow.Nodes.Any(node =>
            node.State == WorkflowNodeState.Successful &&
            node.Kind == WorkflowNodeKind.Calculation &&
            node.JobType != JobTypes.EddPostProcessing &&
            node.CalculationResults is null &&
            !string.IsNullOrWhiteSpace(node.CalculationPath));

}
