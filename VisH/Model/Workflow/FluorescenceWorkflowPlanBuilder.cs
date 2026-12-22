using VisH.Model.CalculationUtils;
using VisH.Model.Enums;
using VisH.Model.GeneralUtils.Enums;

namespace VisH.Model.Workflow;

public sealed class FluorescenceWorkflowPlanBuilder : IWorkflowPlanBuilder
{
    public Workflows WorkflowType => Workflows.Fluorescence;

    public WorkflowPlan Build(
        string workflowId,
        WorkflowLaunchRequest request,
        WorkflowMoleculeInput molecule)
    {
        if (!string.IsNullOrWhiteSpace(molecule.SourceJobId))
        {
            throw new NotSupportedException(
                "The initial fluorescence workflow test supports SMILES input. " +
                "Reusing an existing Job ID will be added in a later step.");
        }

        if (request.MoleculeOptions.Count != 1)
            throw new ArgumentException(
                "The fluorescence workflow requires one charge and multiplicity setting.",
                nameof(request));
        if (request.Calculations.Count != 2)
            throw new ArgumentException(
                "The fluorescence workflow requires optimization and TD-DFT settings.",
                nameof(request));
        if (string.IsNullOrWhiteSpace(molecule.Name) ||
            string.IsNullOrWhiteSpace(molecule.SmilesString) ||
            molecule.GeometryAtoms is not { Length: > 0 } ||
            molecule.GeometryAtoms.Any(atom =>
                string.IsNullOrWhiteSpace(atom.Element) ||
                !double.IsFinite(atom.x) ||
                !double.IsFinite(atom.y) ||
                !double.IsFinite(atom.z)))
        {
            throw new ArgumentException(
                "The fluorescence workflow requires a molecule name, SMILES, and valid 3D coordinates.",
                nameof(molecule));
        }

        if (!int.TryParse(request.MoleculeOptions[0].Charge, out var charge) ||
            request.MoleculeOptions[0].Multiplicity <= 0)
        {
            throw new ArgumentException(
                "Molecule charge and multiplicity are invalid.",
                nameof(request));
        }

        var optimization = CreateParameters(
            molecule,
            request.MoleculeOptions[0],
            request.Calculations[0],
            charge,
            JobTypes.GeometryOptimization);
        var timeDependent = CreateParameters(
            molecule,
            request.MoleculeOptions[0],
            request.Calculations[1],
            charge,
            JobTypes.TimeDependant);

        return EmissionWorkflowDefinition.Create(
            workflowId,
            optimization,
            timeDependent);
    }

    private static BundledConstructionParameters CreateParameters(
        WorkflowMoleculeInput molecule,
        WorkflowMoleculeOptions moleculeOptions,
        WorkflowCalculationOptions calculationOptions,
        int charge,
        JobTypes jobType) =>
        new(
            MoleculeName: molecule.Name,
            SmilesString: molecule.SmilesString,
            Charge: charge.ToString(),
            State: State.S1,
            Memory: calculationOptions.MemoryGb,
            NProcs: calculationOptions.Cpus,
            Functional: calculationOptions.Functional,
            BasisSet: calculationOptions.BasisSet,
            JobType: jobType,
            Solvent: moleculeOptions.Solvent,
            MaxWalltime: calculationOptions.MaxWalltime,
            GeometryOptimizationJobId: null,
            GeometryAtoms: molecule.GeometryAtoms,
            OptionalKeywords: null,
            DispersionCorrection: calculationOptions.AddDispersion,
            ScanContext: null,
            Multiplicity: moleculeOptions.Multiplicity,
            SolvationModel: moleculeOptions.SolvationModel);
}
