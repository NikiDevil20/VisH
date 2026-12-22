using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Text.Json;
using VisH.Model;
using VisH.Model.CalculationProperties;
using VisH.Model.Enums;
using VisH.Model.GeneralUtils;
using VisH.Model.GeneralUtils.FileHandling;
using VisH.Model.GeneralUtils.Hilbert;
using VisH.Model.CalculationObject;
using VisH.Model.PostRun;
using VisH.Model.WPFDisplayObjects;
using VisH.Model.Workflow;

namespace VisH.ViewModel;

public class OverviewViewModel : ViewModelBase
{
    private const double HartreeToElectronVolt = 27.2114;

    private LogFileAnalyzer _logFileAnalyzer;
    private FileHandler _fileHandler;
    private readonly SshService _sshService;
    private readonly JobManager _jobManager;
    public ObservableCollection<TreeNode> RootNodes { get; } = [];
    // public ObservableCollection<DataGridItem> Properties { get; } = [];
    
    public ObservableCollection<DataGridItem> MetaDataGridItems { get; } = [];
    public ObservableCollection<DataGridItem> EnergiesGridItems { get; } = [];
    public ObservableCollection<DataGridItem> FrequenciesGridItems { get; } = [];
    public ObservableCollection<DataGridItem> OrbitalsGridItems{ get; } = [];
    public ObservableCollection<DataGridItem> MethodGridItems { get; } = [];
    private bool _isSpectrumVisible;
    public bool IsSpectrumVisible
    {
        get => _isSpectrumVisible;
        private set => SetProperty(ref _isSpectrumVisible, value);
    }
    public double[] SpectrumWavelengths { get; private set; } = [];
    public double[] SpectrumIntensities { get; private set; } = [];
    public string SpectrumType { get; private set; } = string.Empty;
    private string _moleculeImage = "";
    public string MoleculeImage
    {
        get => _moleculeImage;
        set => SetProperty(ref _moleculeImage, value);
    }
    private string _moleculeName = "";
    public string MoleculeName
    {
        get => _moleculeName;
        set => SetProperty(ref _moleculeName, value);
    }
    private bool _isMoleculeViewerVisible;
    public bool IsMoleculeViewerVisible
    {
        get => _isMoleculeViewerVisible;
        private set => SetProperty(ref _isMoleculeViewerVisible, value);
    }
    private string _moleculeViewerMessage = string.Empty;
    public string MoleculeViewerMessage
    {
        get => _moleculeViewerMessage;
        private set => SetProperty(ref _moleculeViewerMessage, value);
    }
    public string MoleculeViewerPayloadJson { get; private set; } = string.Empty;
    public string MoleculeViewerOrbitalMode { get; private set; } = "HOMO";
    public bool HasHomoCube { get; private set; }
    public bool HasLumoCube { get; private set; }
    public bool IsMoleculeViewerOrbitalSelectorVisible { get; private set; }

    public void SetMoleculeViewerError(string message)
    {
        MoleculeViewerMessage = message;
    }
    private bool _hasValidSelection;
    public bool HasValidSelection
    {
        get => _hasValidSelection;
        set => SetProperty(ref _hasValidSelection, value);
    }
    private DirectoryExtension? SelectedPath { get; set; }
    private TreeNode? _selectedNode;
    public TreeNode? SelectedNode 
    { 
        get => _selectedNode;
        set
        {
            _selectedNode = value;
            if (value is null)
            {
                SelectedPath = null;
                ClearProperties();
                OnPropertyChanged();
                return;
            }
            
            var relativePath = new DirectoryExtension("", _sshService).GetRelativePath(value.FullPath, PathType.Local);
            SelectedPath = new DirectoryExtension(relativePath, _sshService);
            RefreshSelection();
            OnPropertyChanged();
        }
    }
    
    public OverviewViewModel(
        LogFileAnalyzer logFileAnalyzer,
        FileHandler fileHandler,
        SshService sshService,
        JobManager jobManager)
    {
        _logFileAnalyzer = logFileAnalyzer;
        _fileHandler = fileHandler;
        _sshService = sshService;
        _jobManager = jobManager;
        SetupTreeview();
        _fileHandler.ClusterChanged += () => SetupTreeview();
    }

    private void RefreshSelection()
    {
        DisplayProperties();
    }

    private FileExtension? TryGetFileWithEnding(DirectoryExtension? directory, string ending)
    {
        if (directory is null)
            return null;

        var fullPath = directory.GetPath(PathType.Local);
        if (!Directory.Exists(fullPath))
            return null;

        return directory.GetContent(PathType.Local)
            .OfType<FileExtension>()
            .FirstOrDefault(f => f.GetFileName(PathType.Local).EndsWith(ending, StringComparison.OrdinalIgnoreCase));
    }

    private bool StructurePresent()
    {
        if (SelectedPath is null)
            return false;

        if (TryGetFileWithEnding(SelectedPath, ".png") is null)
        {
            return false;
        }
        return true;
    }

    private bool PropertiesPresent()
    {
        if (SelectedPath is null)
            return false;
        
        if (TryGetFileWithEnding(SelectedPath, ".log") is null || TryGetFileWithEnding(SelectedPath, ".lg") is null)
        {
            return false;
        }

        return true;
    }
    
    private void SetMoleculeImage(DirectoryExtension directory)
    {
        if (StructurePresent())
        {
            var pngFile = TryGetFileWithEnding(directory, ".png");
            MoleculeImage = pngFile?.GetPath(PathType.Local) ?? "/VisH;component/Assets/FileNotFound.png";
        }
        else
        {
            MoleculeImage = "/VisH;component/Assets/FileNotFound.png";
        }
    }

    private void ClearProperties()
    {
        MetaDataGridItems.Clear();
        EnergiesGridItems.Clear();
        FrequenciesGridItems.Clear();
        OrbitalsGridItems.Clear();
        MethodGridItems.Clear();
        SpectrumWavelengths = [];
        SpectrumIntensities = [];
        SpectrumType = string.Empty;
        IsSpectrumVisible = false;
        IsMoleculeViewerVisible = false;
        MoleculeViewerMessage = string.Empty;
        MoleculeViewerPayloadJson = string.Empty;
        MoleculeViewerOrbitalMode = "HOMO";
        HasHomoCube = false;
        HasLumoCube = false;
        IsMoleculeViewerOrbitalSelectorVisible = false;
        OnPropertyChanged(nameof(MoleculeViewerPayloadJson));
        OnPropertyChanged(nameof(IsMoleculeViewerOrbitalSelectorVisible));
    }

    private void SetupTreeview()
    {
        var cfg = Config.Load();

        TreeNode root = TreeNode.BuildTree(cfg.LocalRechnungenPath);

        RootNodes.Clear();
        foreach (var child in root.Children)
        {
            RootNodes.Add(child);
        }
    }
    
    private void DisplayProperties()
    {
        if (SelectedPath is null)
        {
            HasValidSelection = false;
            return;
        }
        
        SetMoleculeImage(SelectedPath);

        var workflowManifest = TryGetFileWithEnding(SelectedPath, "workflow.json");
        if (workflowManifest is not null)
        {
            DisplayWorkflowProperties(workflowManifest);
            return;
        }

        if (IsEddDirectory(SelectedPath))
        {
            DisplayEddProperties(SelectedPath);
            return;
        }
        
        if (!PropertiesPresent())
        {
            ClearProperties();
            HasValidSelection = false;
            return;
        }

        var calculationJson = TryGetFileWithEnding(SelectedPath, ".json");
        if (calculationJson is null)
        {
            ClearProperties();
            HasValidSelection = false;
            return;
        }

        var calculation = Calculation.FromJson(calculationJson.GetPath(PathType.Local), _sshService);
        MoleculeName = calculation.MetaData?.JobName ?? "";

        DictToGridItems(SetupMetaData(calculation.MetaData, calculation.GaussianParameters), MetaDataGridItems);
        DictToGridItems(SetupEnergies(calculation.Results), EnergiesGridItems);
        DictToGridItems(SetupFrequencies(calculation.Results), FrequenciesGridItems);
        DictToGridItems(SetupOrbitals(calculation.Results), OrbitalsGridItems);
        DictToGridItems(SetupMethod(calculation.GaussianParameters), MethodGridItems);
        SetSpectrum(calculation);
        SetMoleculeViewer(calculation);
        HasValidSelection = true;
    }

    private void DisplayWorkflowProperties(FileExtension manifestFile)
    {
        ClearProperties();

        CalculationWorkflow workflow;
        try
        {
            workflow = JsonSerializer.Deserialize<CalculationWorkflow>(
                           File.ReadAllText(manifestFile.GetPath(PathType.Local)),
                           new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                       ?? throw new InvalidDataException("Die Workflowdatei ist leer.");
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or JsonException)
        {
            MoleculeViewerMessage = $"Workflowdaten konnten nicht gelesen werden: {exception.Message}";
            HasValidSelection = false;
            return;
        }

        MoleculeName = string.IsNullOrWhiteSpace(workflow.MoleculeName)
            ? workflow.WorkflowFolderName
            : workflow.MoleculeName;
        MetaDataGridItems.Add(new DataGridItem("Workflow", workflow.WorkflowType));
        MetaDataGridItems.Add(new DataGridItem("Workflow ID", workflow.WorkflowId));
        MetaDataGridItems.Add(new DataGridItem("Status", workflow.State.ToString()));
        MetaDataGridItems.Add(new DataGridItem(
            "Fortschritt",
            $"{workflow.CompletedNodeCount}/{workflow.TotalNodeCount} ({workflow.CompletionPercentage:F0} %)"));

        Calculation? optimization = null;
        string? optimizationPath = null;
        Calculation? timeDependent = null;

        foreach (var node in workflow.Nodes)
        {
            MetaDataGridItems.Add(new DataGridItem(
                $"{node.Role} - Status",
                node.State.ToString()));
            MetaDataGridItems.Add(new DataGridItem(
                $"{node.Role} - Job-ID",
                node.JobId ?? ""));
            if (!string.IsNullOrWhiteSpace(node.Error))
            {
                MetaDataGridItems.Add(new DataGridItem(
                    $"{node.Role} - Fehler",
                    node.Error));
            }

            Calculation? calculation;
            try
            {
                calculation = LoadWorkflowCalculation(node);
            }
            catch (Exception exception) when (
                exception is IOException or UnauthorizedAccessException or JsonException)
            {
                MetaDataGridItems.Add(new DataGridItem(
                    $"{node.Role} - Ergebnisfehler",
                    exception.Message));
                continue;
            }

            var results = calculation?.Results ?? node.CalculationResults;
            if (results?.ScfEnergies.Length > 0)
            {
                EnergiesGridItems.Add(new DataGridItem(
                    $"{node.Role} - Gesamtenergie (Hartree)",
                    results.ScfEnergies[^1].ToString("F6", CultureInfo.CurrentCulture)));
            }

            foreach (var artifact in node.Artifacts.Where(artifact =>
                         artifact.Type == ElectronAffinityProcessor.ResultArtifactType &&
                         artifact.NumericValue is not null))
            {
                EnergiesGridItems.Add(new DataGridItem(
                    "Adiabatische Elektronenaffinität (eV)",
                    artifact.NumericValue!.Value.ToString("F6", CultureInfo.CurrentCulture)));
            }

            if (calculation is null)
                continue;

            calculation.Results ??= node.CalculationResults;
            if (node.JobType == JobTypes.GeometryOptimization && optimization is null)
            {
                optimization = calculation;
                optimizationPath = node.CalculationPath;
            }
            else if (node.JobType == JobTypes.TimeDependant && timeDependent is null)
            {
                timeDependent = calculation;
            }
        }

        if (timeDependent is not null)
            SetSpectrum(timeDependent);
        if (optimization is not null)
            SetMoleculeViewer(optimization, optimizationPath);

        HasValidSelection = true;
    }

    private static Calculation? LoadWorkflowCalculation(WorkflowNode node)
    {
        if (string.IsNullOrWhiteSpace(node.CalculationPath))
            return null;

        var calculationJson = Path.Combine(node.CalculationPath, "calculation.json");
        if (!File.Exists(calculationJson))
            return null;

        return JsonSerializer.Deserialize<Calculation>(
            File.ReadAllText(calculationJson),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
    }

    private void DisplayEddProperties(DirectoryExtension directory)
    {
        ClearProperties();

        var cubePath = Directory.EnumerateFiles(directory.GetPath(PathType.Local), "*_EDD.cube",
                SearchOption.TopDirectoryOnly)
            .FirstOrDefault();
        if (cubePath is null)
        {
            MoleculeName = directory.GetFileName();
            MoleculeViewerMessage = "Keine EDD-Cube-Datei in diesem Verzeichnis gefunden.";
            HasValidSelection = true;
            IsMoleculeViewerVisible = true;
            return;
        }

        var geometry = MoleculeDataValidation.ParseCubeGeometry(cubePath);
        MoleculeName = directory.GetFileName();
        if (!geometry.IsValid)
        {
            MoleculeViewerMessage = geometry.Message;
            HasValidSelection = true;
            IsMoleculeViewerVisible = true;
            OnPropertyChanged(nameof(MoleculeViewerPayloadJson));
            return;
        }

        var payload = new
        {
            geometry = ToXyz(geometry.Atoms),
            statusMessage = "Atomgeometrie und EDD-Isflächen aus der EDD-Cube-Datei.",
            homoCube = (string?)null,
            lumoCube = (string?)null,
            densityCube = (string?)null,
            eddCube = ToViewerUrl(cubePath),
            orbitalMode = "EDD",
            isoValue = 0.001,
            opacity = 1.0
        };
        MoleculeViewerPayloadJson = JsonSerializer.Serialize(payload);
        MoleculeViewerMessage = "Atomgeometrie und EDD-Isflächen aus der EDD-Cube-Datei.";
        IsMoleculeViewerVisible = true;
        HasValidSelection = true;
        OnPropertyChanged(nameof(MoleculeViewerPayloadJson));
    }

    private static bool IsEddDirectory(DirectoryExtension directory) =>
        directory.GetFileName().EndsWith("_edd", StringComparison.OrdinalIgnoreCase);

    private void SetMoleculeViewer(
        Calculation calculation,
        string? calculationDirectoryPath = null)
    {
        IsMoleculeViewerVisible = false;
        MoleculeViewerMessage = string.Empty;
        MoleculeViewerPayloadJson = string.Empty;
        MoleculeViewerOrbitalMode = "HOMO";
        HasHomoCube = false;
        HasLumoCube = false;
        IsMoleculeViewerOrbitalSelectorVisible = false;
        OnPropertyChanged(nameof(IsMoleculeViewerOrbitalSelectorVisible));

        if (calculation.GaussianParameters?.Jobtype != JobTypes.GeometryOptimization)
        {
            OnPropertyChanged(nameof(MoleculeViewerPayloadJson));
            return;
        }

        IsMoleculeViewerOrbitalSelectorVisible = true;
        OnPropertyChanged(nameof(IsMoleculeViewerOrbitalSelectorVisible));

        var geometry = calculation.Results?.CoordResults;
        if (string.IsNullOrWhiteSpace(geometry))
        {
            MoleculeViewerMessage = "Keine finale Geometrie für diese Rechnung verfügbar.";
            IsMoleculeViewerVisible = true;
            OnPropertyChanged(nameof(MoleculeViewerPayloadJson));
            return;
        }

        var geometryResult = MoleculeDataValidation.ParseGeometry(geometry);
        if (!geometryResult.IsValid)
        {
            MoleculeViewerMessage = calculation.Results?.GeometryMessage
                ?? geometryResult.Message;
            IsMoleculeViewerVisible = true;
            OnPropertyChanged(nameof(MoleculeViewerPayloadJson));
            return;
        }

        var calculationDirectory = calculationDirectoryPath ??
                                   SelectedPath?.GetPath(PathType.Local);
        if (string.IsNullOrWhiteSpace(calculationDirectory))
        {
            MoleculeViewerMessage = "Das Rechnungsverzeichnis ist nicht verfügbar.";
            IsMoleculeViewerVisible = true;
            OnPropertyChanged(nameof(MoleculeViewerPayloadJson));
            return;
        }

        var cubeErrors = new List<string>();
        string[] files;
        try
        {
            files = Directory.EnumerateFiles(calculationDirectory, "*", SearchOption.TopDirectoryOnly)
                .Where(path => string.Equals(Path.GetExtension(path), ".cube", StringComparison.OrdinalIgnoreCase))
                .ToArray();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            files = [];
            cubeErrors.Add($"Cube-Dateien konnten nicht durchsucht werden: {exception.Message}");
        }
        var xyzGeometry = ToXyz(geometryResult.Atoms);
        var optimizationComplete = IsOptimizationComplete(calculation);
        var topologyMessage = MoleculeDataValidation.HasSameAtomOrder(
            geometryResult.Atoms,
            calculation.Molecule?.GetAtomElements())
            ? string.Empty
            : "Geometrie angezeigt; Bindungstopologie konnte nicht sicher der Molekülstruktur zugeordnet werden.";
        var homoCube = optimizationComplete
            ? FindValidatedCube(files, "homo.cube", geometryResult.Atoms, cubeErrors)
            : null;
        var lumoCube = optimizationComplete
            ? FindValidatedCube(files, "lumo.cube", geometryResult.Atoms, cubeErrors)
            : null;
        var densityCube = optimizationComplete
            ? FindValidatedCube(files, "density.cube", geometryResult.Atoms, cubeErrors)
            : null;
        HasHomoCube = homoCube is not null;
        HasLumoCube = lumoCube is not null;
        MoleculeViewerOrbitalMode = HasHomoCube ? "HOMO" : HasLumoCube ? "LUMO" : "HOMO";
        var statusMessage = string.Join(" ", new[]
        {
            optimizationComplete ? string.Empty :
                "Letzte bekannte Geometrie; Optimierung nicht als vollständig bestätigt.",
            topologyMessage,
            string.Join(" ", cubeErrors)
        }.Where(message => !string.IsNullOrWhiteSpace(message)));
        MoleculeViewerMessage = statusMessage;
        var payload = new
        {
            geometry = xyzGeometry,
            statusMessage,
            homoCube,
            lumoCube,
            densityCube,
            orbitalMode = MoleculeViewerOrbitalMode,
            isoValue = 0.01,
            opacity = 0.85
        };
        MoleculeViewerPayloadJson = JsonSerializer.Serialize(payload);
        IsMoleculeViewerVisible = true;
        OnPropertyChanged(nameof(MoleculeViewerPayloadJson));
    }

    private static string ToXyz(IReadOnlyList<GeometryAtom> atoms)
    {
        var lines = atoms.Select(atom =>
            $"{atom.Element} {atom.X.ToString(System.Globalization.CultureInfo.InvariantCulture)} " +
            $"{atom.Y.ToString(System.Globalization.CultureInfo.InvariantCulture)} " +
            atom.Z.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return $"{atoms.Count}{Environment.NewLine}Optimized geometry{Environment.NewLine}" +
               string.Join(Environment.NewLine, lines);
    }

    private static bool IsOptimizationComplete(Calculation calculation)
    {
        if (calculation.Results?.NormalTermination == true &&
            calculation.Results.OptimizationConverged == true)
        {
            return true;
        }

        return false;
    }

    private static string? FindValidatedCube(
        IReadOnlyList<string> files,
        string expectedName,
        IReadOnlyList<GeometryAtom> geometry,
        ICollection<string> errors)
    {
        var matches = files
            .Where(path => string.Equals(
                Path.GetFileName(path),
                expectedName,
                StringComparison.OrdinalIgnoreCase))
            .ToArray();
        if (matches.Length == 0)
        {
            return null;
        }
        if (matches.Length > 1)
        {
            errors.Add($"Cube-Datei {expectedName} ist mehrdeutig und wurde nicht geladen.");
            return null;
        }

        var validation = MoleculeDataValidation.ValidateCube(matches[0], geometry);
        if (!validation.IsValid)
        {
            errors.Add($"{expectedName}: {validation.Message}");
            return null;
        }

        var relativePath = Path.GetRelativePath(
            Config.Load().LocalRechnungenPath,
            matches[0]).Replace('\\', '/');
        return $"https://molecule.local/{relativePath}";
    }

    private static string ToViewerUrl(string filePath)
    {
        var relativePath = Path.GetRelativePath(
            Config.Load().LocalRechnungenPath,
            filePath).Replace('\\', '/');
        return $"https://molecule.local/{relativePath}";
    }

    private void SetSpectrum(Calculation calculation)
    {
        var peaks = calculation.Results?.Peaks;
        if (calculation.GaussianParameters?.Jobtype != JobTypes.TimeDependant ||
            peaks is null || peaks.Count == 0)
        {
            SpectrumWavelengths = [];
            SpectrumIntensities = [];
            SpectrumType = string.Empty;
            IsSpectrumVisible = false;
            return;
        }

        var minimum = 200.0;
        var maximum = 900.0;
        var wavelengths = new SortedSet<double>();
        for (var wavelength = minimum; wavelength <= maximum; wavelength += 0.1)
        {
            wavelengths.Add(wavelength);
        }

        // foreach (var peak in peaks)
        // {
        //     wavelengths.Add(peak.Wavelength);
        // }

        var peakWavelengths = peaks.Select(peak => peak.Wavelength).ToArray();
        var oscillatorStrengths = peaks.Select(peak => peak.OscillatorStrength).ToArray();
        var spectrum = new SpectrumCalculator().CalculateSpectrum(
            wavelengths.ToArray(), peakWavelengths, oscillatorStrengths);

        SpectrumWavelengths = spectrum.Keys.ToArray();
        SpectrumIntensities = spectrum.Values.ToArray();
        SpectrumType = calculation.Molecule?.State == State.S0 ? "Absorption" : "Emission";
        IsSpectrumVisible = true;
        OnPropertyChanged(nameof(SpectrumWavelengths));
        OnPropertyChanged(nameof(SpectrumIntensities));
        OnPropertyChanged(nameof(SpectrumType));
    }


    private void DictToGridItems(Dictionary<string, string> dict, ObservableCollection<DataGridItem> targetCollection)
    {
        targetCollection.Clear();
        
        foreach (var ele in dict)
        {
            targetCollection.Add(new DataGridItem(ele.Key, ele.Value));
        }
    }
    private Dictionary<string, string> SetupMetaData(MetaData? metaData, GaussianParameters? gaussianParameters)
    {
        var dict = new Dictionary<string, string>();
        if (metaData == null) return dict;
        dict["JobName"] = metaData.JobName ?? "";
        dict["JobId"] = metaData.JobId ?? "";
        dict["Submitted"] = FormatDate(metaData.Dates.SubmittedDate);
        dict["Started"] = FormatDate(metaData.Dates.StartDate);
        dict["Ended"] = FormatDate(metaData.Dates.EndDate);
        dict["Walltime"] = metaData.Ressources.Walltime.ToString();
        dict["CPU Usage"] = FormatCpuUsage(
            metaData.Ressources.UsedCpu,
            gaussianParameters?.NProc ?? metaData.Ressources.UsedCores);
        dict["Memory Usage"] = FormatMemoryUsage(
            metaData.Ressources.UsedMemory,
            gaussianParameters?.Memory ?? 0);
        return dict;
    }

    private static string FormatDate(DateTime date)
    {
        return date == default
            ? ""
            : date.ToString("g", CultureInfo.CurrentCulture);
    }

    private static string FormatCpuUsage(float usedCpu, int requestedCores)
    {
        if (usedCpu <= 0 || requestedCores <= 0)
        {
            return "";
        }

        var percentage = usedCpu / (requestedCores * 100f) * 100f;
        return $"{percentage.ToString("F1", CultureInfo.CurrentCulture)} % of {requestedCores} cores";
    }

    private static string FormatMemoryUsage(float usedMemoryKb, int requestedMemoryGb)
    {
        if (usedMemoryKb <= 0 || requestedMemoryGb <= 0)
        {
            return "";
        }

        var requestedMemoryKb = requestedMemoryGb * 1024f * 1024f;
        var percentage = usedMemoryKb / requestedMemoryKb * 100f;
        return $"{percentage.ToString("F1", CultureInfo.CurrentCulture)} % of {requestedMemoryGb} GB";
    }

    private Dictionary<string, string> SetupEnergies(Results? results)
    {
        var dict = new Dictionary<string, string>();
        if (results == null || results.ScfEnergies.Length == 0) return dict;
        dict["Total Energy"] = results.ScfEnergies[^1].ToString("F6");
        return dict;
    }

    private Dictionary<string, string> SetupFrequencies(Results? results)
    {
        var dict = new Dictionary<string, string>();
        if (results == null || results.AllFreqs.Length == 0) return dict;
        dict["NImag"] = results.AllFreqs.Count(f => f < 0).ToString();
        dict["Lowest"] = results.AllFreqs.Min().ToString("F2");
        dict["Highest"] = results.AllFreqs.Max().ToString("F2");
        return dict;
    }

    private Dictionary<string, string> SetupOrbitals(Results? results)
    {
        var dict = new Dictionary<string, string>();
        if (results?.NHomo is not int homoIndex ||
            homoIndex < 0 ||
            results.MoEnergies.Length <= homoIndex + 1)
        {
            return dict;
        }

        var homo = results.MoEnergies[homoIndex] * HartreeToElectronVolt;
        var lumo = results.MoEnergies[homoIndex + 1] * HartreeToElectronVolt;
        dict["HOMO / eV"] = homo.ToString("F6");
        dict["LUMO / eV"] = lumo.ToString("F6");
        dict["Gap / eV"] = (lumo - homo).ToString("F6");
        return dict;
    }

    private static Dictionary<string, string> SetupMethod(GaussianParameters? gaussianParameters)
    {
        var dict = new Dictionary<string, string>();
        if (gaussianParameters == null) return dict;

        dict["Functional"] = gaussianParameters.Functional.ToString();
        dict["Basis set"] = BasisSetsParser.ToString(gaussianParameters.BasisSet);
        dict["Keywords"] = gaussianParameters.Keywords ?? "";
        dict["Link keywords"] = gaussianParameters.LinkKeywords ?? "";
        return dict;
    }
    
    
}
