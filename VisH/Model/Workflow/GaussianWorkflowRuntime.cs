using VisH.Model.CalculationUtils;
using VisH.Model.GeneralUtils.FileHandling;
using VisH.Model.GeneralUtils.Hilbert;

namespace VisH.Model.Workflow;

public sealed class GaussianWorkflowRuntime
{
    private readonly FileHandler _fileHandler;
    private readonly SshService _sshService;
    private readonly JobManager _jobManager;
    private readonly string _repositoryDirectory;

    public GaussianWorkflowRuntime(
        FileHandler fileHandler,
        SshService sshService,
        JobManager jobManager,
        string repositoryDirectory)
    {
        _fileHandler = fileHandler;
        _sshService = sshService;
        _jobManager = jobManager;
        _repositoryDirectory = repositoryDirectory;
    }

    public WorkflowManager CreateManager(
        IReadOnlyDictionary<string, BundledConstructionParameters> parametersByNodeId)
    {
        return CreateManager(
            new GaussianWorkflowCalculationFactory(_sshService, parametersByNodeId));
    }

    public WorkflowManager CreateManager(WorkflowPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);

        IWorkflowCalculationFactory factory = plan.Workflow.WorkflowType switch
        {
            "ElectronDensityDifference" => new GaussianEddWorkflowCalculationFactory(
                _sshService,
                plan.Parameters["source-optimization"],
                plan.Parameters["density-calculation"],
                plan.Parameters["ground-state-calculation"]),
            _ => new GaussianWorkflowCalculationFactory(
                _sshService,
                plan.Parameters)
        };
        var repository = plan.WorkflowDirectoryPath is null
            ? new JsonWorkflowRepository(_repositoryDirectory)
            : new JsonWorkflowRepository(
                plan.WorkflowDirectoryPath,
                "workflow.json");
        return CreateManager(factory, repository, CreateWorkflowProcessor(plan.Workflow));
    }

    public WorkflowManager CreateManagerForRecovery(string workflowDirectoryPath)
    {
        var repository = new JsonWorkflowRepository(
            workflowDirectoryPath,
            "workflow.json");
        var workflow = repository.Load();
        return new WorkflowManager(
            new PersistedWorkflowSubmissionService(),
            new JobManagerWorkflowStatusService(_jobManager),
            repository,
            CreateWorkflowProcessor(workflow));
    }

    private WorkflowManager CreateManager(
        IWorkflowCalculationFactory factory)
    {
        var repository = new JsonWorkflowRepository(_repositoryDirectory);
        return CreateManager(factory, repository);
    }

    private WorkflowManager CreateManager(
        IWorkflowCalculationFactory factory,
        IWorkflowRepository repository,
        IWorkflowProcessor? processor = null)
    {
        var gateway = new FileHandlerSubmissionGateway(
            _fileHandler,
            _sshService);
        var submissionService = new WorkflowCalculationSubmissionService(
            factory,
            gateway);
        var statusService = new JobManagerWorkflowStatusService(_jobManager);

        return new WorkflowManager(
            submissionService,
            statusService,
            repository,
            processor);
    }

    private static IWorkflowProcessor? CreateWorkflowProcessor(
        CalculationWorkflow workflow)
    {
        if (!workflow.Nodes.Any(node => node.Kind == WorkflowNodeKind.Processing))
            return null;

        return new DelegateWorkflowProcessor(
            new Dictionary<string, Func<WorkflowProcessingRequest, WorkflowProcessingResult>>(
                StringComparer.Ordinal)
            {
                [EnergyDifferenceProcessor.ProcessorType] =
                    new EnergyDifferenceProcessor().Process,
                [ElectronAffinityProcessor.ProcessorType] =
                    new ElectronAffinityProcessor().Process
            });
    }

    public CalculationWorkflow Start(
        WorkflowPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);

        var manager = CreateManager(plan);
        var workflow = manager.Create(plan.Workflow);
        return manager.Start(workflow);
    }

    public bool PrepareLocalCalculationResults(CalculationWorkflow workflow)
    {
        var calculationNodes = workflow.Nodes
            .Where(node => node.Kind == WorkflowNodeKind.Calculation)
            .ToArray();
        if (calculationNodes.Length == 0)
            return false;

        var allCalculationsPrepared = true;
        foreach (var node in calculationNodes)
        {
            if (string.IsNullOrWhiteSpace(node.CalculationPath) ||
                !_fileHandler.DownloadManager.ProcessLocalCalculation(node.CalculationPath))
            {
                allCalculationsPrepared = false;
            }
        }

        return allCalculationsPrepared;
    }

    private sealed class PersistedWorkflowSubmissionService : IWorkflowSubmissionService
    {
        public WorkflowSubmissionResult Submit(WorkflowCalculationRequest request) =>
            throw new InvalidOperationException(
                $"Persisted workflow node '{request.NodeId}' has no submitted job and cannot be resumed without its launch settings.");
    }
}
