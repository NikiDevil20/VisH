using VisH.Model.CalculationUtils;
using VisH.Model.Enums;
using VisH.Model.GeneralUtils.Enums;

namespace VisH.Model.Workflow;

public sealed class ElectronAffinityWorkflowPlanBuilder : IWorkflowPlanBuilder
{
    public Workflows WorkflowType => Workflows.ElectronAffinity;

    public WorkflowPlan Build(
        string workflowId,
        WorkflowLaunchRequest request,
        WorkflowMoleculeInput molecule)
    {
        if (request.MoleculeOptions.Count != 2)
            throw new ArgumentException(
                "The electron-affinity workflow requires neutral and anion settings.",
                nameof(request));
        if (request.Calculations.Count != 2)
            throw new ArgumentException(
                "The electron-affinity workflow requires two optimization settings.",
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
                "The electron-affinity workflow requires a molecule name and valid starting geometry.",
                nameof(molecule));
        }

        var neutralOptions = request.MoleculeOptions[0];
        var anionOptions = request.MoleculeOptions[1];
        if (!int.TryParse(neutralOptions.Charge, out var neutralCharge) ||
            neutralCharge != 0 ||
            neutralOptions.Multiplicity <= 0)
        {
            throw new ArgumentException(
                "The neutral optimization requires charge 0 and a positive multiplicity.",
                nameof(request));
        }
        if (!int.TryParse(anionOptions.Charge, out var anionCharge) ||
            anionCharge != -1 ||
            anionOptions.Multiplicity <= 0)
        {
            throw new ArgumentException(
                "The anion optimization requires charge -1 and a positive multiplicity.",
                nameof(request));
        }

        var neutralParameters = CreateParameters(
            molecule,
            neutralOptions,
            request.Calculations[0],
            neutralCharge);
        var anionParameters = CreateParameters(
            molecule,
            anionOptions,
            request.Calculations[1],
            anionCharge);

        return ElectronAffinityWorkflowDefinition.Create(
            workflowId,
            neutralParameters,
            anionParameters);
    }

    private static BundledConstructionParameters CreateParameters(
        WorkflowMoleculeInput molecule,
        WorkflowMoleculeOptions moleculeOptions,
        WorkflowCalculationOptions calculationOptions,
        int charge) =>
        new(
            MoleculeName: molecule.Name,
            SmilesString: molecule.SmilesString,
            Charge: charge.ToString(),
            State: State.S0,
            Memory: calculationOptions.MemoryGb,
            NProcs: calculationOptions.Cpus,
            Functional: calculationOptions.Functional,
            BasisSet: calculationOptions.BasisSet,
            JobType: JobTypes.GeometryOptimization,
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
