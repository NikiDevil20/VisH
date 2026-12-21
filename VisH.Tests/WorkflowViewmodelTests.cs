using System.Text.Json;
using VisH.Model.CalculationObject;
using VisH.Model.CalculationProperties;
using VisH.Model.GeneralUtils;
using VisH.Model.GeneralUtils.Enums;
using VisH.Model.Enums;
using VisH.Model.PostRun;
using VisH.ViewModel;
using Xunit;

namespace VisH.Tests;

public sealed class WorkflowViewmodelTests
{
    [Fact]
    public void WorkflowMustBeSelectedBeforeLeavingFirstStep()
    {
        var viewModel = new WorkflowViewmodel();

        Assert.False(viewModel.NextButtonCommand.CanExecute(null));

        viewModel.IsFluorescenceSelected = true;

        Assert.Equal(Workflows.Fluorescence, viewModel.SelectedWorkflow);
        Assert.True(viewModel.IsFluorescenceSelected);
        Assert.True(viewModel.NextButtonCommand.CanExecute(null));
    }

    [Fact]
    public void AddMoleculeRequestsSourceChoiceOnlyWhenBothInputsAreSet()
    {
        var viewModel = new WorkflowViewmodel();
        var moleculeSelection = viewModel.MoleculeSelection;
        var sourceDialogRequests = 0;
        moleculeSelection.GeometrySourceRequested += () =>
        {
            sourceDialogRequests++;
            return null;
        };
        moleculeSelection.MoleculeName = "water";

        moleculeSelection.AddMoleculeCommand.Execute(null);
        Assert.Equal(0, sourceDialogRequests);
        Assert.Equal("Enter a SMILES string or a Job ID.", moleculeSelection.ErrorMessage);

        moleculeSelection.SmilesString = "O";
        moleculeSelection.JobId = "job-1";
        moleculeSelection.AddMoleculeCommand.Execute(null);
        Assert.Equal(1, sourceDialogRequests);
        Assert.Empty(moleculeSelection.Molecules);
    }

    [Fact]
    public void NextButtonLabelChangesToStartOnOverviewStep()
    {
        var viewModel = new WorkflowViewmodel();
        var startRequested = false;
        viewModel.StartRequested += () => startRequested = true;

        Assert.Equal("Next", viewModel.NextButtonText);

        viewModel.WorkflowProgress = 4;
        viewModel.NextButtonCommand.Execute(null);

        Assert.Equal("Start", viewModel.NextButtonText);
        Assert.True(startRequested);
    }

    [Fact]
    public void SelectingAnotherWorkflowUpdatesRadioButtonProperties()
    {
        var viewModel = new WorkflowViewmodel
        {
            IsFluorescenceSelected = true
        };

        viewModel.IsElectronAffinitySelected = true;

        Assert.Equal(Workflows.ElectronAffinity, viewModel.SelectedWorkflow);
        Assert.False(viewModel.IsFluorescenceSelected);
        Assert.True(viewModel.IsElectronAffinitySelected);
    }

    [Fact]
    public void WorkflowSelectionIsPreservedAcrossWizardSteps()
    {
        var viewModel = new WorkflowViewmodel
        {
            IsElectronAffinitySelected = true
        };
        viewModel.MoleculeSelection.Molecules.Add(new WorkflowMoleculeViewModel(
            new WorkflowGeometrySelection("Mol", "C", null, [])));

        viewModel.NextStep();
        viewModel.NextStep();
        viewModel.PreviousStep();

        Assert.Equal(1, viewModel.WorkflowProgress);
        Assert.Equal(Workflows.ElectronAffinity, viewModel.SelectedWorkflow);
    }

    [Fact]
    public void FluorescenceProvidesSharedMethodAndPerCalculationResources()
    {
        var viewModel = new WorkflowViewmodel
        {
            IsFluorescenceSelected = true
        };
        var options = Assert.IsType<WorkflowOptionsViewModel>(viewModel.WorkflowOptions);

        Assert.Single(options.MoleculeStates);
        Assert.Single(options.SharedMethodOptions);
        Assert.Equal(2, options.Calculations.Count);
        Assert.All(options.Calculations, calculation =>
            Assert.False(calculation.IncludesMethodSelection));
        Assert.Equal("S1 optimization resources", options.Calculations[0].Title);
        Assert.Equal("TD calculation resources", options.Calculations[1].Title);
    }

    [Fact]
    public void ElectronAffinityProvidesNeutralAndAnionMethodsAndResources()
    {
        var viewModel = new WorkflowViewmodel
        {
            IsElectronAffinitySelected = true
        };
        var options = Assert.IsType<WorkflowOptionsViewModel>(viewModel.WorkflowOptions);

        Assert.Equal(2, options.MoleculeStates.Count);
        Assert.Equal("0", options.MoleculeStates[0].SelectedCharge);
        Assert.Equal("-1", options.MoleculeStates[1].SelectedCharge);
        Assert.Empty(options.SharedMethodOptions);
        Assert.Equal(2, options.Calculations.Count);
        Assert.All(options.Calculations, calculation =>
            Assert.True(calculation.IncludesMethodSelection));
    }

    [Fact]
    public void OverviewShowsSelectedMoleculesAndWorkflowSteps()
    {
        var viewModel = new WorkflowViewmodel
        {
            IsFluorescenceSelected = true
        };
        viewModel.MoleculeSelection.Molecules.Add(new WorkflowMoleculeViewModel(
            new WorkflowGeometrySelection("water", "O", "job-1", [])));

        Assert.Equal("Fluorescence workflow", viewModel.WorkflowTitle);
        Assert.Equal(
            new[] { "S1 geometry optimization", "TD-DFT calculation", "Verification and postprocessing" },
            viewModel.WorkflowSteps.Select(step => step.Description));
        var molecule = Assert.Single(viewModel.MoleculeSelection.Molecules);
        Assert.Equal("water", molecule.Name);
        Assert.Equal("O", molecule.SmilesString);
        Assert.Equal("Job ID: job-1", molecule.SourceDescription);
    }

    [Fact]
    public void CreateLaunchRequestMapsWizardMoleculeMethodAndResources()
    {
        var viewModel = new WorkflowViewmodel
        {
            IsFluorescenceSelected = true
        };
        viewModel.MoleculeSelection.Molecules.Add(new WorkflowMoleculeViewModel(
            new WorkflowGeometrySelection(
                "water",
                "O",
                null,
                [new Atom { Element = "O", x = 0, y = 0, z = 0 }])));
        viewModel.WorkflowOptions!.SharedMethodOptions[0].SelectedFunctional =
            Functionals.wB97XD;
        viewModel.WorkflowOptions.SharedMethodOptions[0].SelectedBasisSet =
            BasisSets.def2svp;
        viewModel.WorkflowOptions.Calculations[0].Cpus = "8";
        viewModel.WorkflowOptions.Calculations[0].MemoryGb = "16";
        viewModel.WorkflowOptions.Calculations[0].WalltimeHours = "24";
        viewModel.WorkflowOptions.Calculations[1].Cpus = "2";
        viewModel.WorkflowOptions.Calculations[1].MemoryGb = "4";
        viewModel.WorkflowOptions.Calculations[1].WalltimeHours = "2";

        var request = viewModel.CreateLaunchRequest();

        Assert.Equal(Workflows.Fluorescence, request.WorkflowType);
        Assert.Equal("water", Assert.Single(request.Molecules).Name);
        Assert.Equal(Functionals.wB97XD, request.Calculations[0].Functional);
        Assert.Equal(8, request.Calculations[0].Cpus);
        Assert.Equal(16, request.Calculations[0].MemoryGb);
        Assert.Equal(TimeSpan.FromHours(2), request.Calculations[1].MaxWalltime);
    }

    [Fact]
    public void SelectionChangesUpdateValuesInWorkflowOptionsViewModel()
    {
        var viewModel = new WorkflowViewmodel
        {
            IsElectronAffinitySelected = true
        };
        var settings = viewModel.WorkflowOptions!.MoleculeStates[1];
        viewModel.MoleculeSelection.Molecules.Add(
            new WorkflowMoleculeViewModel(
                new WorkflowGeometrySelection("Mol", "C", null, [])));

        settings.SelectedMultiplicity = 1;
        settings.SelectedCharge = "-2";
        viewModel.NextStep();
        viewModel.NextStep();
        viewModel.PreviousStep();

        Assert.Equal(1, viewModel.WorkflowProgress);
        Assert.Equal(1, viewModel.WorkflowOptions.MoleculeStates[1].SelectedMultiplicity);
        Assert.Equal("-2", viewModel.WorkflowOptions.MoleculeStates[1].SelectedCharge);
    }

    [Fact]
    public void LocalCalculationLookupFindsJobByIdAndIgnoresArchivedJobs()
    {
        var root = Path.Combine(Path.GetTempPath(), "vish-molecule-tests", Guid.NewGuid().ToString("N"));
        try
        {
            WriteCalculation(root, ["Mol", "S0", "valid"], "job-1", JobState.Successful, true);
            WriteCalculation(
                root,
                ["AlteRechnungen", "Mol", "S0", "old"],
                "job-2",
                JobState.Successful,
                true);

            var finder = new JobFinder(null!, null!);
            var calculation = finder.GetLocalCalculationByJobId("job-1", root);

            Assert.NotNull(calculation);
            Assert.Equal("job-1", calculation.MetaData!.JobId);
            Assert.Null(finder.GetLocalCalculationByJobId("job-2", root));
            Assert.Equal("Mol", calculation.Molecule!.MoleculeName);
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void AddedMoleculeEntryRetainsResolvedCoordinatesAndSourceCalculation()
    {
        var calculation = CreateGeometryCalculation("job-1");
        var atoms = new[] { new Atom { Element = "C", x = 0, y = 0, z = 0 } };
        var selection = new WorkflowGeometrySelection("Mol", "C", "job-1", atoms, calculation);
        var molecule = new WorkflowMoleculeViewModel(selection);

        Assert.Equal("Mol", molecule.Name);
        Assert.Equal("Job ID: job-1", molecule.SourceDescription);
        Assert.Same(calculation, molecule.Selection.ExistingCalculation);
        Assert.Same(atoms, molecule.Selection.GeometryAtoms);
    }

    private static void WriteCalculation(
        string root,
        string[] directoryParts,
        string jobId,
        JobState status,
        bool geometryValid)
    {
        var directory = Path.Combine(directoryParts.Prepend(root).ToArray());
        Directory.CreateDirectory(directory);

        var calculation = CreateGeometryCalculation(jobId, status, geometryValid);
        File.WriteAllText(
            Path.Combine(directory, "calculation.json"),
            JsonSerializer.Serialize(calculation));
    }

    private static Calculation CreateGeometryCalculation(
        string jobId,
        JobState state = JobState.Successful,
        bool geometryValid = true) =>
        new()
        {
            MetaData = new MetaData { JobId = jobId, JobState = state },
            GaussianParameters = new GaussianParameters
            {
                Jobtype = JobTypes.GeometryOptimization
            },
            Molecule = new Molecule
            {
                MoleculeName = "Mol",
                SmilesString = "C",
                Atoms = []
            },
            Results = new Results { GeometryValid = geometryValid }
        };
}
