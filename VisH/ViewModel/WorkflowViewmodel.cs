using System.Windows.Input;
using System.Windows.Media;
using VisH.Model.Enums;
using VisH.Model.GeneralUtils;
using VisH.Model.Workflow;
using VisH.Model.GeneralUtils.Enums;
using VisH.Model.PostRun;

namespace VisH.ViewModel;

public class WorkflowViewmodel : ViewModelBase
{
    private int _workflowProgress;
    private Workflows? _selectedWorkflow;

    public WorkflowViewmodel(JobFinder? jobFinder = null)
    {
        MoleculeSelection = new WorkflowMoleculeSelectionViewModel(jobFinder);
        MoleculeSelection.Molecules.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(MoleculeSelection.SelectedGeometries));
            CommandManager.InvalidateRequerySuggested();
        };
        BackButtonCommand = new RelayCommand(
            _ => PreviousStep(),
            _ => WorkflowProgress > 0);

        NextButtonCommand = new RelayCommand(
            _ => AdvanceOrStart(),
            _ => CanAdvance());
    }

    public RelayCommand BackButtonCommand { get; }
    public RelayCommand NextButtonCommand { get; }
    public WorkflowMoleculeSelectionViewModel MoleculeSelection { get; }
    public string NextButtonText => WorkflowProgress == 4 ? "Start" : "Next";
    public event Action? StartRequested;

    public Workflows? SelectedWorkflow
    {
        get => _selectedWorkflow;
        set
        {
            if (!SetProperty(ref _selectedWorkflow, value))
                return;

            OnPropertyChanged(nameof(IsFluorescenceSelected));
            OnPropertyChanged(nameof(IsElectronAffinitySelected));
            OnPropertyChanged(nameof(WorkflowTitle));
            OnPropertyChanged(nameof(WorkflowSteps));
            WorkflowOptions = SelectedWorkflow is { } workflow
                ? WorkflowOptionsViewModel.Create(workflow)
                : null;
            OnPropertyChanged(nameof(WorkflowOptions));
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public WorkflowOptionsViewModel? WorkflowOptions { get; private set; }

    public string WorkflowTitle => SelectedWorkflow switch
    {
        Workflows.Fluorescence => "Fluorescence workflow",
        Workflows.ElectronAffinity => "Electron affinity workflow",
        _ => "Workflow overview"
    };

    public IReadOnlyList<WorkflowOverviewStep> WorkflowSteps => SelectedWorkflow switch
    {
        Workflows.Fluorescence =>
        [
            new WorkflowOverviewStep(1, "S1 geometry optimization"),
            new WorkflowOverviewStep(2, "TD-DFT calculation"),
            new WorkflowOverviewStep(3, "Verification and postprocessing")
        ],
        Workflows.ElectronAffinity =>
        [
            new WorkflowOverviewStep(1, "S0 geometry optimization"),
            new WorkflowOverviewStep(2, "Anion geometry optimization"),
            new WorkflowOverviewStep(3, "Verification and electron-affinity calculation")
        ],
        _ => []
    };

    public bool IsFluorescenceSelected
    {
        get => SelectedWorkflow == Workflows.Fluorescence;
        set
        {
            if (value)
                SelectedWorkflow = Workflows.Fluorescence;
        }
    }

    public bool IsElectronAffinitySelected
    {
        get => SelectedWorkflow == Workflows.ElectronAffinity;
        set
        {
            if (value)
                SelectedWorkflow = Workflows.ElectronAffinity;
        }
    }

    public int WorkflowProgress
    {
        get => _workflowProgress;
        set
        {
            if (!SetProperty(ref _workflowProgress, value))
                return;

            OnPropertyChanged(nameof(SelectWorkflowIndicator));
            OnPropertyChanged(nameof(ChooseMoleculeIndicator));
            OnPropertyChanged(nameof(MoleculeSettingsIndicator));
            OnPropertyChanged(nameof(MethodSettingsIndicator));
            OnPropertyChanged(nameof(OverviewIndicator));
            OnPropertyChanged(nameof(NextButtonText));
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public void NextStep()
    {
        if (WorkflowProgress < 4 &&
            CanAdvance())
        {
            WorkflowProgress++;
        }
    }

    public void PreviousStep()
    {
        if (WorkflowProgress > 0)
        {
            WorkflowProgress--;
        }
    }

    public WorkflowLaunchRequest CreateLaunchRequest()
    {
        if (SelectedWorkflow is not { } workflow)
            throw new InvalidOperationException("Select a workflow before starting.");
        if (MoleculeSelection.Molecules.Count == 0)
            throw new InvalidOperationException("Add at least one molecule before starting.");
        if (WorkflowOptions is null)
            throw new InvalidOperationException("Workflow settings are not available.");

        var moleculeInputs = MoleculeSelection.Molecules
            .Select(molecule => new WorkflowMoleculeInput(
                molecule.Name,
                molecule.Selection.SmilesString,
                molecule.Selection.GeometryAtoms
                    .Select(atom => new Atom
                    {
                        Element = atom.Element,
                        x = atom.x,
                        y = atom.y,
                        z = atom.z
                    })
                    .ToArray(),
                molecule.Selection.JobId))
            .ToArray();

        var moleculeOptions = WorkflowOptions.MoleculeStates
            .Select(settings => new WorkflowMoleculeOptions(
                settings.SelectedCharge,
                settings.SelectedMultiplicity,
                settings.SelectedSolvent,
                settings.SelectedSolvationModel))
            .ToArray();

        var sharedMethod = WorkflowOptions.SharedMethodOptions.SingleOrDefault();
        var calculationOptions = WorkflowOptions.Calculations
            .Select(settings =>
            {
                var method = settings.IncludesMethodSelection
                    ? (settings.SelectedFunctional, settings.SelectedBasisSet, settings.AddDispersion)
                    : sharedMethod is null
                        ? throw new InvalidOperationException(
                            $"No shared method is configured for '{settings.Title}'.")
                        : (sharedMethod.SelectedFunctional, sharedMethod.SelectedBasisSet,
                            sharedMethod.AddDispersion);

                if (!int.TryParse(settings.Cpus, out var cpus) || cpus <= 0)
                    throw new ArgumentException(
                        $"Enter a positive CPU count for '{settings.Title}'.");
                if (!int.TryParse(settings.MemoryGb, out var memoryGb) || memoryGb <= 0)
                    throw new ArgumentException(
                        $"Enter a positive memory amount for '{settings.Title}'.");
                if (!double.TryParse(
                        settings.WalltimeHours,
                        System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture,
                        out var walltimeHours) ||
                    !double.IsFinite(walltimeHours) ||
                    walltimeHours <= 0 ||
                    walltimeHours > TimeSpan.MaxValue.TotalHours)
                {
                    throw new ArgumentException(
                        $"Enter a positive walltime in hours for '{settings.Title}'.");
                }

                return new WorkflowCalculationOptions(
                    method.Item1,
                    method.Item2,
                    cpus,
                    memoryGb,
                    TimeSpan.FromHours(walltimeHours),
                    method.Item3);
            })
            .ToArray();

        return new WorkflowLaunchRequest(
            workflow,
            moleculeInputs,
            moleculeOptions,
            calculationOptions);
    }

    private void AdvanceOrStart()
    {
        if (WorkflowProgress == 4)
        {
            StartRequested?.Invoke();
            return;
        }

        NextStep();
    }

    private bool CanAdvance() => WorkflowProgress switch
    {
        0 => SelectedWorkflow.HasValue,
        1 => MoleculeSelection.Molecules.Count > 0,
        _ => true
    };

    public Brush SelectWorkflowIndicator => GetIndicatorBrush(0);
    public Brush ChooseMoleculeIndicator => GetIndicatorBrush(1);
    public Brush MoleculeSettingsIndicator => GetIndicatorBrush(2);
    public Brush MethodSettingsIndicator => GetIndicatorBrush(3);
    public Brush OverviewIndicator => GetIndicatorBrush(4);

    private Brush GetIndicatorBrush(int step)
    {
        if (step < WorkflowProgress)
            return new SolidColorBrush(Color.FromRgb(0, 106, 179));

        if (step == WorkflowProgress)
            return new SolidColorBrush(Colors.Orange);

        return new SolidColorBrush(Colors.LightGray);
    }
}

public sealed record WorkflowOverviewStep(int Number, string Description);