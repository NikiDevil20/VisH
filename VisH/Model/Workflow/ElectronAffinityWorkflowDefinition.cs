using VisH.Model.CalculationUtils;
using VisH.Model.Enums;

namespace VisH.Model.Workflow;

public static class ElectronAffinityWorkflowDefinition
{
    public const string NeutralOptimizationNodeId = "neutral-optimization";
    public const string AnionOptimizationNodeId = "anion-optimization";
    public const string PostProcessingNodeId = "electron-affinity";
    public const string WorkflowType = "ElectronAffinity";

    public static WorkflowPlan Create(
        string workflowId,
        BundledConstructionParameters neutralParameters,
        BundledConstructionParameters anionParameters)
    {
        if (neutralParameters.JobType != JobTypes.GeometryOptimization ||
            anionParameters.JobType != JobTypes.GeometryOptimization)
        {
            throw new ArgumentException(
                "Electron-affinity calculations must both use GeometryOptimization.");
        }

        var workflow = new CalculationWorkflow
        {
            WorkflowId = workflowId,
            WorkflowType = WorkflowType,
            Nodes =
            [
                new WorkflowNode
                {
                    NodeId = NeutralOptimizationNodeId,
                    Role = "NeutralOptimization",
                    JobType = neutralParameters.JobType,
                    Cpus = neutralParameters.NProcs,
                    MemoryGb = neutralParameters.Memory
                },
                new WorkflowNode
                {
                    NodeId = AnionOptimizationNodeId,
                    Role = "AnionOptimization",
                    JobType = anionParameters.JobType,
                    Cpus = anionParameters.NProcs,
                    MemoryGb = anionParameters.Memory
                },
                new WorkflowNode
                {
                    NodeId = PostProcessingNodeId,
                    Role = "ElectronAffinityPostProcessing",
                    Kind = WorkflowNodeKind.Processing,
                    ProcessorType = ElectronAffinityProcessor.ProcessorType,
                    DependsOn = [NeutralOptimizationNodeId, AnionOptimizationNodeId]
                }
            ]
        };

        return new WorkflowPlan(
            workflow,
            new Dictionary<string, BundledConstructionParameters>
            {
                [NeutralOptimizationNodeId] = neutralParameters,
                [AnionOptimizationNodeId] = anionParameters
            });
    }
}
