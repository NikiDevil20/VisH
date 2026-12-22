using System.Text.Json;
using VisH.Model.CalculationObject;
using VisH.Model.CalculationUtils;
using VisH.Model.CalculationProperties;
using VisH.Model.Enums;
using VisH.Model.GeneralUtils;
using VisH.Model.GeneralUtils.Enums;
using VisH.Model.PostRun;
using VisH.Model.Workflow;
using Xunit;

namespace VisH.Tests;

public sealed class ElectronAffinityWorkflowTests
{
    [Fact]
    public void PlanCreatesIndependentNeutralAndAnionOptimizationsFromStartingGeometry()
    {
        var molecule = new WorkflowMoleculeInput(
            "water",
            "O",
            [new Atom { Element = "O", x = 0, y = 0, z = 0 }],
            "source-job");
        var request = new WorkflowLaunchRequest(
            Workflows.ElectronAffinity,
            [molecule],
            [
                new WorkflowMoleculeOptions("0", 1),
                new WorkflowMoleculeOptions("-1", 2)
            ],
            [
                new WorkflowCalculationOptions(
                    Functionals.B3LYP,
                    BasisSets.def2svp,
                    8,
                    16,
                    TimeSpan.FromHours(4)),
                new WorkflowCalculationOptions(
                    Functionals.B3LYP,
                    BasisSets.def2svp,
                    4,
                    8,
                    TimeSpan.FromHours(2))
            ]);

        var plan = new ElectronAffinityWorkflowPlanBuilder().Build(
            "ea-test",
            request,
            molecule);

        var neutral = plan.Parameters[ElectronAffinityWorkflowDefinition.NeutralOptimizationNodeId];
        var anion = plan.Parameters[ElectronAffinityWorkflowDefinition.AnionOptimizationNodeId];
        Assert.Equal("0", neutral.Charge);
        Assert.Equal("-1", anion.Charge);
        Assert.Null(neutral.GeometryOptimizationJobId);
        Assert.Null(anion.GeometryOptimizationJobId);
        Assert.Same(molecule.GeometryAtoms, neutral.GeometryAtoms);
        Assert.Same(molecule.GeometryAtoms, anion.GeometryAtoms);

        var calculations = plan.Workflow.Nodes
            .Where(node => node.Kind == WorkflowNodeKind.Calculation)
            .ToArray();
        Assert.Equal(2, calculations.Length);
        Assert.All(calculations, node => Assert.Empty(node.DependsOn));
        Assert.Equal(
            [ElectronAffinityWorkflowDefinition.NeutralOptimizationNodeId,
                ElectronAffinityWorkflowDefinition.AnionOptimizationNodeId],
            plan.Workflow.Nodes.Single(node =>
                node.NodeId == ElectronAffinityWorkflowDefinition.PostProcessingNodeId).DependsOn);
    }

    [Fact]
    public void ProcessingWaitsForDownloadedResultsAndCalculatesNeutralMinusAnionInEv()
    {
        using var fixture = new WorkflowTestFixture();
        var processor = new DelegateWorkflowProcessor(
            new Dictionary<string, Func<WorkflowProcessingRequest, WorkflowProcessingResult>>
            {
                [ElectronAffinityProcessor.ProcessorType] =
                    new ElectronAffinityProcessor().Process
            });
        var manager = fixture.CreateManager(processor);
        var workflow = manager.Create(
            "ea-processing",
            ElectronAffinityWorkflowDefinition.WorkflowType,
            [
                new WorkflowNode
                {
                    NodeId = ElectronAffinityWorkflowDefinition.NeutralOptimizationNodeId,
                    Role = "NeutralOptimization",
                    JobType = JobTypes.GeometryOptimization
                },
                new WorkflowNode
                {
                    NodeId = ElectronAffinityWorkflowDefinition.AnionOptimizationNodeId,
                    Role = "AnionOptimization",
                    JobType = JobTypes.GeometryOptimization
                },
                new WorkflowNode
                {
                    NodeId = ElectronAffinityWorkflowDefinition.PostProcessingNodeId,
                    Role = "ElectronAffinityPostProcessing",
                    Kind = WorkflowNodeKind.Processing,
                    ProcessorType = ElectronAffinityProcessor.ProcessorType,
                    DependsOn =
                    [
                        ElectronAffinityWorkflowDefinition.NeutralOptimizationNodeId,
                        ElectronAffinityWorkflowDefinition.AnionOptimizationNodeId
                    ]
                }
            ]);

        manager.Start(workflow);
        Assert.Equal(2, fixture.Submissions.Count);
        Assert.All(fixture.Submissions, submission =>
            Assert.Empty(submission.DependencyJobIds));

        fixture.Statuses["job-1"] = JobState.Successful;
        fixture.Statuses["job-2"] = JobState.Successful;
        var awaitingDownloads = manager.Refresh("ea-processing");
        Assert.Equal(
            WorkflowNodeState.WaitingForDependencies,
            awaitingDownloads.Nodes.Single(node =>
                node.NodeId == ElectronAffinityWorkflowDefinition.PostProcessingNodeId).State);

        var persistedWorkflow = fixture.Repository.Load("ea-processing");
        persistedWorkflow.Nodes.Single(node =>
                node.NodeId == ElectronAffinityWorkflowDefinition.NeutralOptimizationNodeId)
            .CalculationResults = new Results
            {
                NormalTermination = true,
                OptimizationConverged = true,
                ScfEnergies = [-100.0]
            };
        persistedWorkflow.Nodes.Single(node =>
                node.NodeId == ElectronAffinityWorkflowDefinition.AnionOptimizationNodeId)
            .CalculationResults = new Results
            {
                NormalTermination = true,
                OptimizationConverged = true,
                ScfEnergies = [-100.1]
            };
        fixture.Repository.Save(persistedWorkflow);

        var completed = manager.Refresh("ea-processing");
        var result = Assert.Single(completed.Nodes.Single(node =>
            node.NodeId == ElectronAffinityWorkflowDefinition.PostProcessingNodeId).Artifacts);
        Assert.Equal(ElectronAffinityProcessor.ResultArtifactType, result.Type);
        Assert.Equal(2.7211386245988, result.NumericValue!.Value, precision: 10);
        Assert.Equal("eV", result.Unit);
        Assert.Equal(WorkflowState.Successful, completed.State);
    }

    [Fact]
    public void LocalRefreshProcessesCompletedCalculationFilesWithoutPollingCluster()
    {
        using var fixture = new WorkflowTestFixture();
        var processor = new DelegateWorkflowProcessor(
            new Dictionary<string, Func<WorkflowProcessingRequest, WorkflowProcessingResult>>
            {
                [ElectronAffinityProcessor.ProcessorType] =
                    new ElectronAffinityProcessor().Process
            });
        var manager = fixture.CreateManager(processor);
        var workflow = manager.Create(
            "ea-local-recovery",
            ElectronAffinityWorkflowDefinition.WorkflowType,
            [
                new WorkflowNode
                {
                    NodeId = ElectronAffinityWorkflowDefinition.NeutralOptimizationNodeId,
                    Role = "NeutralOptimization",
                    JobType = JobTypes.GeometryOptimization
                },
                new WorkflowNode
                {
                    NodeId = ElectronAffinityWorkflowDefinition.AnionOptimizationNodeId,
                    Role = "AnionOptimization",
                    JobType = JobTypes.GeometryOptimization
                },
                new WorkflowNode
                {
                    NodeId = ElectronAffinityWorkflowDefinition.PostProcessingNodeId,
                    Role = "ElectronAffinityPostProcessing",
                    Kind = WorkflowNodeKind.Processing,
                    ProcessorType = ElectronAffinityProcessor.ProcessorType,
                    DependsOn =
                    [
                        ElectronAffinityWorkflowDefinition.NeutralOptimizationNodeId,
                        ElectronAffinityWorkflowDefinition.AnionOptimizationNodeId
                    ]
                }
            ]);
        manager.Start(workflow);

        var persistedWorkflow = fixture.Repository.Load("ea-local-recovery");
        fixture.WriteLocalCalculation(
            persistedWorkflow,
            ElectronAffinityWorkflowDefinition.NeutralOptimizationNodeId,
            "neutral",
            -100.0);
        fixture.WriteLocalCalculation(
            persistedWorkflow,
            ElectronAffinityWorkflowDefinition.AnionOptimizationNodeId,
            "anion",
            -100.1);
        fixture.Repository.Save(persistedWorkflow);

        var refreshed = manager.RefreshFromLocalResults("ea-local-recovery");

        var result = Assert.Single(refreshed.Nodes.Single(node =>
            node.NodeId == ElectronAffinityWorkflowDefinition.PostProcessingNodeId).Artifacts);
        Assert.Equal(ElectronAffinityProcessor.ResultArtifactType, result.Type);
        Assert.Equal(2.7211386245988, result.NumericValue!.Value, precision: 10);
        Assert.Equal(WorkflowState.Successful, refreshed.State);
    }

    [Fact]
    public void CalculationNamesDistinguishIonsAndIncrementNormally()
    {
        var anionName = NameGenerator.GetCalculationName(
            "water",
            JobTypes.GeometryOptimization,
            State.S0,
            nameQualifier: "anion");
        var cationName = NameGenerator.GetCalculationName(
            "water",
            JobTypes.GeometryOptimization,
            State.S0,
            nameQualifier: "cation");

        Assert.Equal("water_anion_opt", anionName);
        Assert.Equal("water_cation_opt", cationName);
        Assert.Equal("water_anion_opt_2", NameGenerator.GetUniqueCalculationName(
            NameGenerator.GetUniqueCalculationName(anionName)));
    }

    private sealed class WorkflowTestFixture : IDisposable
    {
        private readonly FakeSubmissionService _submissionService = new();
        private readonly FakeStatusService _statusService = new();
        private readonly string _repositoryDirectory = Path.Combine(
            Path.GetTempPath(),
            "vish-electron-affinity-tests",
            Guid.NewGuid().ToString("N"));

        public JsonWorkflowRepository Repository { get; }
        public string RootDirectory => _repositoryDirectory;
        public List<WorkflowCalculationRequest> Submissions => _submissionService.Submissions;
        public Dictionary<string, JobState> Statuses => _statusService.Statuses;

        public WorkflowTestFixture()
        {
            Repository = new JsonWorkflowRepository(_repositoryDirectory);
        }

        public WorkflowManager CreateManager(IWorkflowProcessor processor) =>
            new(_submissionService, _statusService, Repository, processor);

        public void Dispose()
        {
            if (Directory.Exists(_repositoryDirectory))
                Directory.Delete(_repositoryDirectory, recursive: true);
        }

        public void WriteLocalCalculation(
            CalculationWorkflow workflow,
            string nodeId,
            string directoryName,
            double energy)
        {
            var node = workflow.Nodes.Single(candidate => candidate.NodeId == nodeId);
            node.CalculationPath = Path.Combine(_repositoryDirectory, directoryName);
            Directory.CreateDirectory(node.CalculationPath);
            File.WriteAllText(
                Path.Combine(node.CalculationPath, "calculation.json"),
                JsonSerializer.Serialize(new Calculation
                {
                    MetaData = new MetaData { JobState = JobState.Successful },
                    Results = new Results
                    {
                        NormalTermination = true,
                        OptimizationConverged = true,
                        ScfEnergies = [energy]
                    }
                }));
        }

        private sealed class FakeSubmissionService : IWorkflowSubmissionService
        {
            public List<WorkflowCalculationRequest> Submissions { get; } = [];

            public WorkflowSubmissionResult Submit(WorkflowCalculationRequest request)
            {
                Submissions.Add(request);
                return new WorkflowSubmissionResult(
                    $"job-{Submissions.Count}",
                    $"{request.NodeId}-calculation");
            }
        }

        private sealed class FakeStatusService : IWorkflowStatusService
        {
            public Dictionary<string, JobState> Statuses { get; } = [];

            public JobState GetStatus(string jobId) =>
                Statuses.TryGetValue(jobId, out var state) ? state : JobState.Queue;
        }
    }
}
