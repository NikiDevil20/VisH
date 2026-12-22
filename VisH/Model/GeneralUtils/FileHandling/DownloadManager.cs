using System.ComponentModel;
using System.IO;
using System.Windows.Input;
using VisH.Model.CalculationObject;
using VisH.Model.Enums;
using VisH.Model.GeneralUtils.Hilbert;
using VisH.Model.GeneralUtils;
using VisH.ViewModel;

namespace VisH.Model.GeneralUtils.FileHandling;

public class DownloadManager : ViewModelBase
{
    private readonly JobManager _jobManager;
    private readonly PythonBridge _pythonBridge = new();
    private readonly SemaphoreSlim _downloadLock = new(1, 1);

    public DownloadManager(JobManager jobManager)
    {
        _jobManager = jobManager;
    }

    private bool _isDownloading { get; set; }
    public bool IsDownloading
    {
        get => _isDownloading;
        set
        {
            if (_isDownloading != value)
            {
                _isDownloading = value;
                OnPropertyChanged();
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }
    private double _downloadPercentage { get; set; }
    public double DownloadPercentage
    {
        get => _downloadPercentage;
        set
        {
            _downloadPercentage = value;
            OnPropertyChanged();
        }
    }
    private string _currentFileName { get; set; }
    public string CurrentFileName
    {
        get => _currentFileName;
        set
        {
            _currentFileName = value;
            OnPropertyChanged();
        }
    }
    private double _localDownloadPercentage { get; set; }
    public double LocalDownloadPercentage
    {
        get => _localDownloadPercentage;
        set
        {
            _localDownloadPercentage = value;
            OnPropertyChanged();
        }
    }
    
    public async Task<bool> DownloadFolder(DirectoryExtension directory)
    {
        if (IsDownloading)
        {
            return false;
        }

        await _downloadLock.WaitAsync();
        try
        {
            IsDownloading = true;
            DownloadPercentage = 0;
            CurrentFileName = "";
            LocalDownloadPercentage = 0;
            
            var progress = new Progress<DownloadProgress>(p =>
            {
                CurrentFileName = $"Downloading {p.CurrentFileName}";
                DownloadPercentage = p.TotalBytes > 0 ? 100.0 * p.TotalBytesDownloaded / p.TotalBytes : 0;
                LocalDownloadPercentage = p.CurrentFileSize > 0 ? 100.0 * p.CurrentBytesDownloaded / p.CurrentFileSize : 0;
            });

            var success = await Task.Run(() => _jobManager.DownloadFolder(directory, progress));
            if (success)
            {
                UpdateDownloadedCalculation(directory);
            }

            return success;
        }
        finally
        {
            DownloadPercentage = 100;
            CurrentFileName = "";
            LocalDownloadPercentage = 100;
            IsDownloading = false;
            _downloadLock.Release();
        }
    }

    private void UpdateDownloadedCalculation(DirectoryExtension directory)
    {
        ProcessLocalCalculation(directory.GetPath(PathType.Local));
    }

    public bool ProcessLocalCalculation(string calculationDirectory)
    {
        var calculationJsonPath = Path.Combine(calculationDirectory, "calculation.json");
        var logPath = Directory.Exists(calculationDirectory)
            ? Directory.EnumerateFiles(calculationDirectory, "*.log").FirstOrDefault()
            : null;
        var lgPath = Directory.Exists(calculationDirectory)
            ? Directory.EnumerateFiles(calculationDirectory, "*.lg").FirstOrDefault()
            : null;

        if (!File.Exists(calculationJsonPath) ||
            string.IsNullOrWhiteSpace(logPath) ||
            string.IsNullOrWhiteSpace(lgPath))
        {
            return false;
        }

        var existingCalculation = Calculation.FromJson(calculationJsonPath, null!);
        var optimizationResultsArePresent =
            existingCalculation.GaussianParameters?.Jobtype != JobTypes.GeometryOptimization ||
            existingCalculation.Results?.OptimizationConverged is not null;
        if ((existingCalculation.MetaData?.JobState is JobState.Successful or JobState.Failed) &&
            existingCalculation.Results?.NormalTermination is not null &&
            existingCalculation.Results.ScfEnergies.Length > 0 &&
            optimizationResultsArePresent)
        {
            return true;
        }

        var scriptResult = _pythonBridge.ExecuteScriptWithStatus(
            "ParseLogfile.py",
            [logPath, calculationDirectory]);
        if (scriptResult.exitCode != 0)
        {
            throw new InvalidOperationException(
                $"Could not parse calculation log '{logPath}': {scriptResult.stderr}");
        }

        var resultJsonPath = Path.Combine(calculationDirectory, "result.json");
        if (!File.Exists(resultJsonPath))
        {
            throw new InvalidOperationException(
                $"The calculation parser did not create '{resultJsonPath}'.");
        }

        var calculation = Calculation.FromJson(calculationJsonPath, null!);
        calculation.UpdateFromDownloadedFiles(resultJsonPath, lgPath, logPath);
        calculation.SaveCalculation();
        return true;
    }
}
