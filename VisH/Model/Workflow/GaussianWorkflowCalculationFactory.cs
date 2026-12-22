using System.IO;
using VisH.Model.CalculationObject;
using VisH.Model.CalculationUtils;
using VisH.Model.Enums;
using VisH.Model.GeneralUtils.Hilbert;

namespace VisH.Model.Workflow;

public sealed class GaussianWorkflowCalculationFactory : IWorkflowCalculationFactory
{
    private readonly SshService _sshService;
    private readonly IReadOnlyDictionary<string, BundledConstructionParameters>
        _parametersByNodeId;

    public GaussianWorkflowCalculationFactory(
        SshService sshService,
        IReadOnlyDictionary<string, BundledConstructionParameters> parametersByNodeId)
    {
        _sshService = sshService;
        _parametersByNodeId = parametersByNodeId;
    }

    public Calculation Create(
        WorkflowCalculationRequest request,
        IReadOnlyList<WorkflowNode> dependencyNodes)
    {
        if (!_parametersByNodeId.TryGetValue(request.NodeId, out var parameters))
        {
            throw new InvalidOperationException(
                $"No Gaussian parameters are configured for workflow node '{request.NodeId}'.");
        }

        if (parameters.JobType != request.JobType)
        {
            throw new InvalidOperationException(
                $"Workflow node '{request.NodeId}' requests {request.JobType}, " +
                $"but its Gaussian parameters specify {parameters.JobType}.");
        }

        return request.JobType switch
        {
            JobTypes.GeometryOptimization =>
                CalculationBuilder.GeometryOptimization(
                    parameters,
                    _sshService,
                    GetWorkflowPathPrefix(request, parameters),
                    GetCalculationNameQualifier(parameters)),
            JobTypes.TimeDependant => CreateTimeDependent(
                request,
                parameters,
                dependencyNodes),
            JobTypes.SinglePoint => CreateSinglePoint(
                request,
                parameters,
                dependencyNodes),
            _ => throw new NotSupportedException(
                $"Gaussian workflow creation does not support {request.JobType}.")
        };
    }

    private Calculation CreateTimeDependent(
        WorkflowCalculationRequest request,
        BundledConstructionParameters parameters,
        IReadOnlyList<WorkflowNode> dependencyNodes)
    {
        var dependency = GetSingleDependency(dependencyNodes);
        var checkpointPath = GetCheckpointPath(dependency);
        var jobId = GetJobId(dependency);

        return CalculationBuilder.TimeDependant(
            parameters,
            jobId,
            checkpointPath,
            _sshService,
            relativePathPrefix: GetWorkflowPathPrefix(request, parameters));
    }

    private Calculation CreateSinglePoint(
        WorkflowCalculationRequest request,
        BundledConstructionParameters parameters,
        IReadOnlyList<WorkflowNode> dependencyNodes)
    {
        var dependency = GetSingleDependency(dependencyNodes);
        return CalculationBuilder.SinglePoint(
            parameters,
            GetJobId(dependency),
            _sshService,
            useSchedulerDependency: request.DependencyPolicy ==
                                    WorkflowDependencyPolicy.SchedulerAfterOk,
            relativePathPrefix: GetWorkflowPathPrefix(request, parameters));
    }

    private static string GetWorkflowPathPrefix(
        WorkflowCalculationRequest request,
        BundledConstructionParameters parameters)
    {
        var workflowDirectoryName = string.IsNullOrWhiteSpace(request.WorkflowFolderName)
            ? request.WorkflowId
            : request.WorkflowFolderName;
        return Path.Combine(parameters.MoleculeName, workflowDirectoryName);
    }

    private static string? GetCalculationNameQualifier(
        BundledConstructionParameters parameters)
    {
        if (!int.TryParse(parameters.Charge, out var charge))
            throw new ArgumentException(
                "Workflow calculation charge must be an integer.",
                nameof(parameters));

        return charge switch
        {
            < 0 => "anion",
            > 0 => "cation",
            _ => null
        };
    }

    private static WorkflowNode GetSingleDependency(
        IReadOnlyList<WorkflowNode> dependencyNodes)
    {
        if (dependencyNodes.Count != 1)
        {
            throw new InvalidOperationException(
                "This Gaussian calculation requires exactly one dependency.");
        }

        return dependencyNodes[0];
    }

    private static string GetJobId(WorkflowNode dependency)
    {
        if (string.IsNullOrWhiteSpace(dependency.JobId))
            throw new InvalidOperationException(
                $"Dependency '{dependency.NodeId}' has no submitted job ID.");

        return dependency.JobId;
    }

    private static string GetCheckpointPath(WorkflowNode dependency)
    {
        var checkpoint = dependency.Artifacts.SingleOrDefault(artifact =>
            string.Equals(artifact.Type, "Checkpoint", StringComparison.OrdinalIgnoreCase));
        if (checkpoint is null || string.IsNullOrWhiteSpace(checkpoint.RelativePath))
        {
            throw new InvalidOperationException(
                $"Dependency '{dependency.NodeId}' does not provide a checkpoint artifact.");
        }

        return checkpoint.RelativePath;
    }
}
