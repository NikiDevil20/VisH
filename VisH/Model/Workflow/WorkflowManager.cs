using System.IO;
using System.Text.Json;
using Serilog;
using VisH.Model.CalculationObject;
using VisH.Model.Enums;

namespace VisH.Model.Workflow;

public sealed class WorkflowManager
{
    private readonly IWorkflowSubmissionService _submissionService;
    private readonly IWorkflowStatusService _statusService;
    private readonly IWorkflowRepository _repository;
    private readonly IWorkflowProcessor? _processor;

    public WorkflowManager(
        IWorkflowSubmissionService submissionService,
        IWorkflowStatusService statusService,
        IWorkflowRepository repository,
        IWorkflowProcessor? processor = null)
    {
        _submissionService = submissionService;
        _statusService = statusService;
        _repository = repository;
        _processor = processor;
    }

    public CalculationWorkflow Create(
        string workflowId,
        string workflowType,
        IEnumerable<WorkflowNode> nodes)
    {
        if (string.IsNullOrWhiteSpace(workflowId))
            throw new ArgumentException("Workflow ID is required.", nameof(workflowId));
        if (string.IsNullOrWhiteSpace(workflowType))
            throw new ArgumentException("Workflow type is required.", nameof(workflowType));

        return Create(new CalculationWorkflow
        {
            WorkflowId = workflowId,
            WorkflowType = workflowType,
            Nodes = nodes.ToList()
        });
    }

    public CalculationWorkflow Create(CalculationWorkflow workflow)
    {
        ArgumentNullException.ThrowIfNull(workflow);
        Validate(workflow);
        _repository.Save(workflow);
        return workflow;
    }

    public CalculationWorkflow Start(CalculationWorkflow workflow)
    {
        ArgumentNullException.ThrowIfNull(workflow);
        Validate(workflow);
        RefreshAndSchedule(workflow);
        _repository.Save(workflow);
        return workflow;
    }

    public CalculationWorkflow Refresh(string workflowId)
    {
        var workflow = _repository.Load(workflowId);
        RefreshAndSchedule(workflow);
        _repository.Save(workflow);
        return workflow;
    }

    public CalculationWorkflow RefreshFromLocalResults(string workflowId)
    {
        var workflow = _repository.Load(workflowId);
        RefreshAndSchedule(
            workflow,
            refreshJobStatuses: false,
            submitCalculationNodes: false,
            inferSuccessfulCalculationsFromLocalFiles: true);
        _repository.Save(workflow);
        return workflow;
    }

    private void RefreshAndSchedule(
        CalculationWorkflow workflow,
        bool refreshJobStatuses = true,
        bool submitCalculationNodes = true,
        bool inferSuccessfulCalculationsFromLocalFiles = false)
    {
        if (refreshJobStatuses)
        {
            foreach (var node in workflow.Nodes.Where(node => node.JobId is not null &&
                                                              !node.IsTerminal))
            {
                var jobState = _statusService.GetStatus(node);
                node.State = jobState switch
                {
                    JobState.Successful => WorkflowNodeState.Successful,
                    JobState.Failed => WorkflowNodeState.Failed,
                    JobState.Running => WorkflowNodeState.Running,
                    JobState.Queue or JobState.Held or JobState.Begun =>
                        WorkflowNodeState.Submitted,
                    _ => node.State
                };
            }
        }

        foreach (var node in workflow.Nodes)
            RefreshCalculationResults(node, inferSuccessfulCalculationsFromLocalFiles);

        foreach (var node in workflow.Nodes.Where(node => !node.IsTerminal))
        {
            var dependencies = node.DependsOn
                .Select(dependencyId => workflow.Nodes.Single(candidate =>
                    candidate.NodeId == dependencyId))
                .ToArray();
            if (dependencies.Any(dependency => dependency.State ==
                                               WorkflowNodeState.Failed))
            {
                node.State = WorkflowNodeState.Failed;
                node.Error = "A dependency failed.";
            }
        }

        foreach (var node in workflow.Nodes.Where(node =>
                     node.State is WorkflowNodeState.Planned or
                         WorkflowNodeState.WaitingForDependencies))
        {
            if (node.Kind == WorkflowNodeKind.Calculation && !submitCalculationNodes)
                continue;

            var dependencies = node.DependsOn
                .Select(dependencyId => workflow.Nodes.Single(candidate =>
                    candidate.NodeId == dependencyId))
                .ToArray();

            if (!DependenciesAreReady(node, dependencies))
            {
                node.State = WorkflowNodeState.WaitingForDependencies;
                continue;
            }

            try
            {
                if (node.Kind == WorkflowNodeKind.Processing)
                {
                    if (_processor is null)
                        throw new InvalidOperationException(
                            $"Workflow node '{node.NodeId}' requires a processor.");
                    if (string.IsNullOrWhiteSpace(node.ProcessorType))
                        throw new InvalidOperationException(
                            $"Workflow processing node '{node.NodeId}' has no processor type.");

                    var result = _processor.Process(new WorkflowProcessingRequest(
                        workflow.WorkflowId,
                        node.NodeId,
                        node.ProcessorType,
                        dependencies));
                    node.Artifacts = result.Artifacts.ToList();
                    node.State = WorkflowNodeState.Successful;
                    _repository.Save(workflow);
                    continue;
                }

                var request = new WorkflowCalculationRequest(
                    workflow.WorkflowId,
                    node.NodeId,
                    node.Role,
                    node.JobType,
                    node.Cpus,
                    node.MemoryGb,
                    dependencies.Select(dependency => dependency.JobId!).ToArray(),
                    dependencies,
                    node.DependencyPolicy,
                    workflow.WorkflowFolderName);
                var submission = _submissionService.Submit(request);
                node.JobId = submission.JobId;
                node.CalculationPath = submission.CalculationPath;
                if (submission.Artifacts is not null)
                    node.Artifacts = submission.Artifacts.ToList();
                node.State = WorkflowNodeState.Submitted;
            }
            catch (Exception exception)
            {
                Log.Error(
                    exception,
                    "Workflow {WorkflowId} node {NodeId} ({Role}) failed.",
                    workflow.WorkflowId,
                    node.NodeId,
                    node.Role);
                node.State = WorkflowNodeState.Failed;
                node.Error = exception.Message;
            }

            _repository.Save(workflow);
        }

        workflow.State = workflow.Nodes.Any(node => node.State ==
                                                   WorkflowNodeState.Failed)
            ? WorkflowState.Failed
            : workflow.Nodes.All(node => node.State ==
                                         WorkflowNodeState.Successful)
                ? WorkflowState.Successful
                : workflow.Nodes.Any(node => node.State ==
                                             WorkflowNodeState.Successful)
                    ? WorkflowState.PartiallyCompleted
                    : WorkflowState.Running;
    }

    private static void Validate(CalculationWorkflow workflow)
    {
        if (string.IsNullOrWhiteSpace(workflow.WorkflowId))
            throw new ArgumentException("Workflow ID is required.");
        if (string.IsNullOrWhiteSpace(workflow.WorkflowType))
            throw new ArgumentException("Workflow type is required.");
        if (workflow.Nodes.Count == 0)
            throw new ArgumentException("A workflow requires at least one node.");

        var ids = workflow.Nodes.Select(node => node.NodeId).ToArray();
        if (ids.Any(string.IsNullOrWhiteSpace) || ids.Distinct().Count() != ids.Length)
            throw new ArgumentException("Workflow node IDs must be unique and non-empty.");

        var knownIds = ids.ToHashSet(StringComparer.Ordinal);
        if (workflow.Nodes.Any(node => node.DependsOn.Any(dependency =>
                !knownIds.Contains(dependency))))
            throw new ArgumentException("Workflow contains an unknown dependency.");
        if (workflow.Nodes.Any(node =>
                node.DependencyPolicy == WorkflowDependencyPolicy.SchedulerAfterOk &&
                (node.Kind != WorkflowNodeKind.Calculation || node.DependsOn.Count == 0)))
        {
            throw new ArgumentException(
                "Scheduler afterok dependencies require a calculation node with dependencies.");
        }

        var visiting = new HashSet<string>(StringComparer.Ordinal);
        var visited = new HashSet<string>(StringComparer.Ordinal);
        foreach (var node in workflow.Nodes)
            Visit(node.NodeId);

        return;

        void Visit(string nodeId)
        {
            if (visited.Contains(nodeId))
                return;
            if (!visiting.Add(nodeId))
                throw new ArgumentException("Workflow dependencies must be acyclic.");

            var node = workflow.Nodes.Single(candidate => candidate.NodeId == nodeId);
            foreach (var dependency in node.DependsOn)
                Visit(dependency);

            visiting.Remove(nodeId);
            visited.Add(nodeId);
        }
    }

    private static bool DependenciesAreReady(
        WorkflowNode node,
        IReadOnlyList<WorkflowNode> dependencies)
    {
        if (node.DependencyPolicy == WorkflowDependencyPolicy.SchedulerAfterOk)
        {
            return dependencies.All(dependency =>
                !string.IsNullOrWhiteSpace(dependency.JobId));
        }

        if (!dependencies.All(dependency =>
                dependency.State == WorkflowNodeState.Successful))
        {
            return false;
        }

        if (node.Kind != WorkflowNodeKind.Processing ||
            (node.ProcessorType != EnergyDifferenceProcessor.ProcessorType &&
             node.ProcessorType != ElectronAffinityProcessor.ProcessorType))
        {
            return true;
        }

        return dependencies.All(dependency =>
            dependency.Artifacts.Any(artifact =>
                string.Equals(artifact.Type, "Energy", StringComparison.OrdinalIgnoreCase) &&
                artifact.NumericValue is not null) ||
            dependency.CalculationResults is not null);
    }

    private static void RefreshCalculationResults(
        WorkflowNode node,
        bool inferSuccessfulCalculationFromLocalFile = false)
    {
        if (string.IsNullOrWhiteSpace(node.CalculationPath))
        {
            return;
        }

        var calculationJsonPath = Path.Combine(node.CalculationPath, "calculation.json");
        if (!File.Exists(calculationJsonPath))
            return;

        try
        {
            var calculation = JsonSerializer.Deserialize<Calculation>(
                File.ReadAllText(calculationJsonPath),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (inferSuccessfulCalculationFromLocalFile &&
                node.Kind == WorkflowNodeKind.Calculation &&
                calculation?.MetaData?.JobState == JobState.Successful &&
                calculation.Results?.NormalTermination == true)
            {
                node.State = WorkflowNodeState.Successful;
            }

            if (node.State == WorkflowNodeState.Successful &&
                calculation?.Results is not null &&
                (inferSuccessfulCalculationFromLocalFile ||
                 node.CalculationResults is null))
            {
                node.CalculationResults = calculation.Results;
                node.ResultError = null;
            }
        }
        catch (JsonException exception)
        {
            node.ResultError = exception.Message;
        }
        catch (IOException exception)
        {
            node.ResultError = exception.Message;
        }
        catch (UnauthorizedAccessException exception)
        {
            node.ResultError = exception.Message;
        }
    }
}
