using VisH.Model.Enums;
using VisH.Model.GeneralUtils;
using VisH.Model.GeneralUtils.Enums;

namespace VisH.Model.Workflow;

public sealed record WorkflowLaunchRequest(
    Workflows WorkflowType,
    IReadOnlyList<WorkflowMoleculeInput> Molecules,
    IReadOnlyList<WorkflowMoleculeOptions> MoleculeOptions,
    IReadOnlyList<WorkflowCalculationOptions> Calculations);

public sealed record WorkflowMoleculeInput(
    string Name,
    string SmilesString,
    Atom[] GeometryAtoms,
    string? SourceJobId);

public sealed record WorkflowMoleculeOptions(
    string Charge,
    int Multiplicity,
    Solvents Solvent = Solvents.None,
    SolvationModels SolvationModel = SolvationModels.SMD);

public sealed record WorkflowCalculationOptions(
    Functionals Functional,
    BasisSets BasisSet,
    int Cpus,
    int MemoryGb,
    TimeSpan MaxWalltime,
    bool AddDispersion = false);

public interface IWorkflowPlanBuilder
{
    Workflows WorkflowType { get; }

    WorkflowPlan Build(
        string workflowId,
        WorkflowLaunchRequest request,
        WorkflowMoleculeInput molecule);
}

public sealed class WorkflowPlanBuilderRegistry
{
    private readonly IReadOnlyDictionary<Workflows, IWorkflowPlanBuilder> _builders;

    public WorkflowPlanBuilderRegistry(IEnumerable<IWorkflowPlanBuilder> builders)
    {
        var registeredBuilders = builders.ToArray();
        if (registeredBuilders.Select(builder => builder.WorkflowType).Distinct().Count() !=
            registeredBuilders.Length)
        {
            throw new ArgumentException(
                "Only one plan builder can be registered for each workflow type.",
                nameof(builders));
        }

        _builders = registeredBuilders.ToDictionary(builder => builder.WorkflowType);
    }

    public WorkflowPlan Build(
        string workflowId,
        WorkflowLaunchRequest request,
        WorkflowMoleculeInput molecule)
    {
        if (!_builders.TryGetValue(request.WorkflowType, out var builder))
        {
            throw new NotSupportedException(
                $"Workflow type '{request.WorkflowType}' has no registered plan builder.");
        }

        return builder.Build(workflowId, request, molecule);
    }
}
