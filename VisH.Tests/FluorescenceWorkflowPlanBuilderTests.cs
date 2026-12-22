using VisH.Model.Enums;
using VisH.Model.CalculationUtils;
using VisH.Model.GeneralUtils;
using VisH.Model.GeneralUtils.Enums;
using VisH.Model.Workflow;
using Xunit;

namespace VisH.Tests;

public sealed class FluorescenceWorkflowPlanBuilderTests
{
    [Fact]
    public void BuildCreatesOptimizationThenDependentTdCalculation()
    {
        var molecule = new WorkflowMoleculeInput(
            "water",
            "O",
            [new Atom { Element = "O", x = 0, y = 0, z = 0 }],
            null);
        var request = new WorkflowLaunchRequest(
            Workflows.Fluorescence,
            [molecule],
            [new WorkflowMoleculeOptions(
                "0",
                1,
                Solvents.Chloroform,
                SolvationModels.PCM)],
            [
                new WorkflowCalculationOptions(
                    Functionals.wB97XD,
                    BasisSets.def2svp,
                    8,
                    16,
                    TimeSpan.FromHours(24),
                    AddDispersion: true),
                new WorkflowCalculationOptions(
                    Functionals.wB97XD,
                    BasisSets.def2svp,
                    2,
                    4,
                    TimeSpan.FromHours(2),
                    AddDispersion: true)
            ]);

        var plan = new FluorescenceWorkflowPlanBuilder().Build(
            "test-workflow",
            request,
            molecule);

        Assert.Equal("Emission", plan.Workflow.WorkflowType);
        Assert.Equal(2, plan.Workflow.Nodes.Count);
        Assert.Equal(
            JobTypes.GeometryOptimization,
            plan.Workflow.Nodes[0].JobType);
        Assert.Equal(JobTypes.TimeDependant, plan.Workflow.Nodes[1].JobType);
        Assert.Equal(
            "excited-state-optimization",
            Assert.Single(plan.Workflow.Nodes[1].DependsOn));
        Assert.Equal(
            WorkflowDependencyPolicy.SchedulerAfterOk,
            plan.Workflow.Nodes[1].DependencyPolicy);

        var optimizationParameters = plan.Parameters["excited-state-optimization"];
        Assert.Equal(8, optimizationParameters.NProcs);
        Assert.Equal(16, optimizationParameters.Memory);
        Assert.Equal(State.S1, optimizationParameters.State);
        Assert.Equal(1, optimizationParameters.Multiplicity);
        Assert.Equal(Solvents.Chloroform, optimizationParameters.Solvent);
        Assert.Equal(SolvationModels.PCM, optimizationParameters.SolvationModel);
        Assert.True(optimizationParameters.DispersionCorrection);
        Assert.Contains(
            "SCRF=(PCM,Solvent=Chloroform)",
            new KeywordSelector().GetKeywords(optimizationParameters)["keywords"]);
        Assert.Contains(
            "EmpiricalDispersion=GD3BJ",
            new KeywordSelector().GetKeywords(optimizationParameters)["keywords"]);

        var tdParameters = plan.Parameters["emission-spectrum"];
        Assert.Equal(2, tdParameters.NProcs);
        Assert.Equal(4, tdParameters.Memory);
        Assert.Equal(TimeSpan.FromHours(2), tdParameters.MaxWalltime);
        Assert.True(tdParameters.DispersionCorrection);
        Assert.Contains(
            "SCRF=(PCM,Solvent=Chloroform",
            new KeywordSelector().GetKeywords(tdParameters)["keywords"]);
        Assert.Contains(
            "EmpiricalDispersion=GD3BJ",
            new KeywordSelector().GetKeywords(tdParameters)["keywords"]);
    }

    [Fact]
    public void BuildRejectsJobIdUntilCheckpointReuseIsImplemented()
    {
        var molecule = new WorkflowMoleculeInput(
            "water",
            "O",
            [new Atom { Element = "O", x = 0, y = 0, z = 0 }],
            "job-1");
        var request = new WorkflowLaunchRequest(
            Workflows.Fluorescence,
            [molecule],
            [new WorkflowMoleculeOptions("0", 1)],
            [
                new WorkflowCalculationOptions(
                    Functionals.wB97XD,
                    BasisSets.def2svp,
                    8,
                    16,
                    TimeSpan.FromHours(24)),
                new WorkflowCalculationOptions(
                    Functionals.wB97XD,
                    BasisSets.def2svp,
                    2,
                    4,
                    TimeSpan.FromHours(2))
            ]);

        Assert.Throws<NotSupportedException>(() =>
            new FluorescenceWorkflowPlanBuilder().Build(
                "test-workflow",
                request,
                molecule));
    }
}
