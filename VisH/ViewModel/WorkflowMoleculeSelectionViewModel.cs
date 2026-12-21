using System.Collections.ObjectModel;
using System.IO;
using System.Text.Json;
using System.Windows.Input;
using VisH.Model.CalculationObject;
using VisH.Model.CalculationProperties;
using VisH.Model.GeneralUtils;
using VisH.Model.PostRun;
using VisH.Model.Enums;

namespace VisH.ViewModel;

public enum WorkflowGeometrySource
{
    Smiles,
    JobId
}

public sealed class WorkflowMoleculeSelectionViewModel : ViewModelBase
{
    private readonly JobFinder? _jobFinder;
    private readonly PythonBridge _pythonBridge = new();
    private string _moleculeName = string.Empty;
    private string _smilesString = string.Empty;
    private string _jobId = string.Empty;
    private string? _errorMessage;

    public WorkflowMoleculeSelectionViewModel(JobFinder? jobFinder = null)
    {
        _jobFinder = jobFinder;
        AddMoleculeCommand = new RelayCommand(
            _ => AddMolecule(),
            _ => !string.IsNullOrWhiteSpace(MoleculeName));
        RemoveMoleculeCommand = new RelayCommand(
            item => RemoveMolecule(item as WorkflowMoleculeViewModel),
            item => item is WorkflowMoleculeViewModel);
    }

    public ObservableCollection<WorkflowMoleculeViewModel> Molecules { get; } = [];
    public RelayCommand AddMoleculeCommand { get; }
    public RelayCommand RemoveMoleculeCommand { get; }

    public event Func<WorkflowGeometrySource?>? GeometrySourceRequested;

    public string MoleculeName
    {
        get => _moleculeName;
        set
        {
            if (SetProperty(ref _moleculeName, value))
                CommandManager.InvalidateRequerySuggested();
        }
    }

    public string SmilesString
    {
        get => _smilesString;
        set => SetProperty(ref _smilesString, value);
    }

    public string JobId
    {
        get => _jobId;
        set => SetProperty(ref _jobId, value);
    }

    public string? ErrorMessage
    {
        get => _errorMessage;
        private set => SetProperty(ref _errorMessage, value);
    }

    public IReadOnlyList<WorkflowGeometrySelection> SelectedGeometries =>
        Molecules.Select(molecule => molecule.Selection).ToArray();

    private void AddMolecule()
    {
        ErrorMessage = null;
        var hasSmiles = !string.IsNullOrWhiteSpace(SmilesString);
        var hasJobId = !string.IsNullOrWhiteSpace(JobId);
        WorkflowGeometrySource? source = (hasSmiles, hasJobId) switch
        {
            (true, true) => GeometrySourceRequested?.Invoke(),
            (true, false) => WorkflowGeometrySource.Smiles,
            (false, true) => WorkflowGeometrySource.JobId,
            _ => null
        };

        if (!hasSmiles && !hasJobId)
        {
            ErrorMessage = "Enter a SMILES string or a Job ID.";
            return;
        }

        if (source is null)
            return;

        var name = MoleculeName.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            ErrorMessage = "Enter a molecule name.";
            return;
        }

        try
        {
            var selection = source == WorkflowGeometrySource.Smiles
                ? CreateFromSmiles(name)
                : CreateFromJobId(name);

            if (Molecules.Any(molecule =>
                    (!string.IsNullOrWhiteSpace(selection.JobId) &&
                     string.Equals(molecule.Selection.JobId, selection.JobId, StringComparison.OrdinalIgnoreCase)) ||
                    (string.IsNullOrWhiteSpace(selection.JobId) &&
                     string.IsNullOrWhiteSpace(molecule.Selection.JobId) &&
                     string.Equals(molecule.Selection.SmilesString, selection.SmilesString, StringComparison.Ordinal))))
            {
                ErrorMessage = "This molecule or job has already been added.";
                return;
            }

            Molecules.Add(new WorkflowMoleculeViewModel(selection));
            MoleculeName = string.Empty;
            SmilesString = string.Empty;
            JobId = string.Empty;
            OnPropertyChanged(nameof(SelectedGeometries));
        }
        catch (Exception exception) when (
            exception is ArgumentException or IOException or InvalidOperationException or
                UnauthorizedAccessException or System.ComponentModel.Win32Exception or JsonException)
        {
            ErrorMessage = exception.Message;
        }
    }

    private WorkflowGeometrySelection CreateFromSmiles(string name)
    {
        var smiles = SmilesString.Trim();
        if (string.IsNullOrWhiteSpace(smiles))
            throw new ArgumentException("Enter a SMILES string to create a new geometry.");

        if (!Molecule.IsValidSmiles(smiles))
            throw new ArgumentException("The SMILES string is invalid.");

        var coordinatesJson = _pythonBridge.ExecuteScript("CoordBuilder.py", [smiles]);
        var atoms = JsonSerializer.Deserialize<Atom[]>(
            coordinatesJson,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        if (atoms is not { Length: > 0 })
            throw new InvalidOperationException("No 3D coordinates could be generated from the SMILES string.");

        return new WorkflowGeometrySelection(name, smiles, null, atoms);
    }

    private WorkflowGeometrySelection CreateFromJobId(string name)
    {
        var jobId = JobId.Trim();
        if (string.IsNullOrWhiteSpace(jobId))
            throw new ArgumentException("Enter a Job ID to load an existing geometry.");
        if (_jobFinder is null)
            throw new InvalidOperationException("Local calculation lookup is not available.");

        var calculation = _jobFinder.GetLocalCalculationByJobId(jobId);
        if (calculation is null)
            throw new ArgumentException($"No local calculation was found for Job ID '{jobId}'.");

        if (calculation.GaussianParameters?.Jobtype != JobTypes.GeometryOptimization ||
            calculation.MetaData?.JobState != JobState.Successful ||
            calculation.Results?.GeometryValid != true ||
            calculation.Results.NormalTermination != true ||
            calculation.Molecule?.Atoms is not { Length: > 0 } ||
            string.IsNullOrWhiteSpace(calculation.Molecule.SmilesString))
        {
            throw new ArgumentException(
                $"The calculation for Job ID '{jobId}' is not a successful geometry optimization with a valid saved geometry.");
        }

        return new WorkflowGeometrySelection(
            name,
            calculation.Molecule.SmilesString,
            jobId,
            calculation.Molecule.Atoms,
            calculation);
    }

    private void RemoveMolecule(WorkflowMoleculeViewModel? molecule)
    {
        if (molecule is null || !Molecules.Remove(molecule))
            return;

        OnPropertyChanged(nameof(SelectedGeometries));
    }
}

public sealed class WorkflowMoleculeViewModel : ViewModelBase
{
    public WorkflowMoleculeViewModel(WorkflowGeometrySelection selection)
    {
        Selection = selection;
    }

    public WorkflowGeometrySelection Selection { get; }
    public string Name => Selection.MoleculeName;
    public string SmilesString => Selection.SmilesString;
    public string SourceDescription => string.IsNullOrWhiteSpace(Selection.JobId)
        ? $"SMILES: {Selection.SmilesString}"
        : $"Job ID: {Selection.JobId}";
}

public sealed record WorkflowGeometrySelection(
    string MoleculeName,
    string SmilesString,
    string? JobId,
    Atom[] GeometryAtoms,
    Calculation? ExistingCalculation = null);
