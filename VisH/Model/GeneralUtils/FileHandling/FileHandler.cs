using System.IO;
using Serilog;
using VisH.Model.CalculationUtils;
using VisH.Model.CalculationObject;
using VisH.Model.CalculationUtils;
using VisH.Model.Enums;
using VisH.Model.GeneralUtils.Hilbert;

namespace VisH.Model.GeneralUtils.FileHandling;

public class FileHandler
{
    public DownloadManager DownloadManager { get; set; }
    
    private SshService _sshService;
    private FileTransferService _fileTransferService;
    private JobStarter _jobStarter;

    public event Action? ClusterChanged;
    
    public FileHandler(
        SshService sshService,
        FileTransferService fileTransferService,
        JobStarter jobStarter,
        JobManager jobManager)
    {
        _sshService = sshService;
        _fileTransferService = fileTransferService;
        _jobStarter = jobStarter;
        DownloadManager = new DownloadManager(jobManager);
    }
    
    public async Task<bool> Download(DirectoryExtension directory)
    {
        bool success = await DownloadManager.DownloadFolder(directory);
        ClusterChanged?.Invoke();
        return success;
    }
    
    public string[] Upload(
        Calculation[] calculations,
        Action<Calculation>? beforeSubmit = null,
        bool notifyClusterChanged = true)
    {
        string[] clusterDirectories = new string[calculations.Length];
        
        Runner runner = new Runner(_jobStarter, _sshService, _fileTransferService);

        for (int i = 0; i < calculations.Length; i++)
        {
            var calculation = calculations[i];
            var stage = "preparing calculation files";
            try
            {
                calculation.WriteFiles();
                var paths = calculation.Paths
                    ?? throw new InvalidOperationException(
                        "Calculation paths are required before upload.");
                clusterDirectories[i] =
                    paths.RelativeDirectory.GetPath(PathType.Cluster);
                var gstartFile = paths.GstartFile;
                var localFiles = calculation.GaussianParameters?.Jobtype ==
                                 JobTypes.EddPostProcessing
                    ? new[] { gstartFile.GetPath() }
                    : new[]
                    {
                        paths.GaussianInputFile.GetPath(),
                        gstartFile.GetPath()
                    };
                var remoteFiles = calculation.GaussianParameters?.Jobtype ==
                                  JobTypes.EddPostProcessing
                    ? new[] { gstartFile.GetPath(PathType.Cluster) }
                    : new[]
                    {
                        paths.GaussianInputFile.GetPath(PathType.Cluster),
                        gstartFile.GetPath(PathType.Cluster)
                    };

                stage = "SFTP upload";
                runner.UploadJob(
                    localFiles,
                    remoteFiles,
                    clusterDirectories[i]);
                stage = "pre-submit operation";
                beforeSubmit?.Invoke(calculation);
            }
            catch (Exception exception)
            {
                Log.Error(
                    exception,
                    "{Stage} for calculation {CalculationName} failed.",
                    stage,
                    calculation.MetaData?.JobName);
                throw new InvalidOperationException(
                    $"{stage} for calculation '{calculation.MetaData?.JobName}' failed: " +
                    exception.Message,
                    exception);
            }
        }

        string[] jobIds;
        try
        {
            jobIds = runner.SubmitJobs(clusterDirectories);
        }
        catch (Exception exception)
        {
            Log.Error(
                exception,
                "Submitting {CalculationCount} calculation(s) to the cluster scheduler failed.",
                calculations.Length);
            throw new InvalidOperationException(
                $"SSH/qsub submission failed: {exception.Message}",
                exception);
        }

        if (notifyClusterChanged)
        {
            try
            {
                ClusterChanged?.Invoke();
            }
            catch (Exception exception)
            {
                Log.Error(
                    exception,
                    "Refreshing cluster state after submitting calculations failed.");
                throw new InvalidOperationException(
                    $"Cluster status refresh after qsub failed: {exception.Message}",
                    exception);
            }
        }

        return jobIds;
    }

    public void CopyCheckpoint(FileExtension source, FileExtension destination)
    {
        _fileTransferService.ConnectAndExecute(() =>
        {
            string clusterSource = source.GetPath(PathType.Cluster);
            string localSource = source.GetPath(PathType.Local);
            string clusterDestination = destination.GetPath(PathType.Cluster);

            if (_fileTransferService.RemoteFileExists(clusterSource))
            {
                _fileTransferService.CopyFile(clusterSource, clusterDestination);
                return;
            }

            if (File.Exists(localSource))
            {
                _fileTransferService.UploadLocalFile(localSource, clusterDestination);
                return;
            }

            throw new FileNotFoundException(
                $"The checkpoint file for job '{source.GetDirectory(PathType.Local)}' " +
                "was not found on the cluster or locally.",
                localSource);
        });
    }

}
