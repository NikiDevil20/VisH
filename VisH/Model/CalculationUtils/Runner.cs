using VisH.Model.GeneralUtils.Hilbert;


namespace VisH.Model.CalculationUtils;

public class Runner
{
    private JobStarter _jobStarter;
    private SshService _sshService;
    private FileTransferService _fileTransferService;

    public Runner(JobStarter jobStarter, SshService sshService, FileTransferService fileTransferService)
    {
        _jobStarter = jobStarter;
        _sshService = sshService;
        _fileTransferService = fileTransferService;
    }

    public void UploadJob(
        string[] localFilePaths,
        string[] remoteFilePaths,
        string clusterDirectory
        )
    {
        Console.WriteLine("Runner");
        foreach (var file in remoteFilePaths)
        {
            Console.WriteLine(file);
        }
        
        _fileTransferService.ConnectAndExecute(() =>
            _fileTransferService.UploadFiles(localFilePaths, remoteFilePaths, clusterDirectory)
            );
    }

    public string[] SubmitJobs(string[] clusterDirectories)
    {
        var jobCount = clusterDirectories.Length;
        
        var unparsedJobIds = _sshService.ConnectAndExecute(() =>
            _jobStarter.Run(clusterDirectories)
        );
        
        var jobIds = ParseJobIds(unparsedJobIds, jobCount);
        
        return jobIds;
    }

    public static string[] ParseJobIds(string unparsedJobIds, int jobCount)
    {
        ArgumentNullException.ThrowIfNull(unparsedJobIds);
        ArgumentOutOfRangeException.ThrowIfNegative(jobCount);

        var jobIds = new string[jobCount];
        var submittedJobs = new bool[jobCount];
        int? currentJobIndex = null;
        string? currentJobId = null;

        foreach (var rawLine in unparsedJobIds.Split(
                     ['\r', '\n'],
                     StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (TryParseMarker(rawLine, "__start_", out var startIndex))
            {
                if (currentJobIndex.HasValue)
                    throw new InvalidOperationException(
                        "A job submission start marker was encountered before the previous job ended.");
                if (startIndex >= jobCount)
                    throw new InvalidOperationException(
                        $"The submission output contains unexpected job index {startIndex}.");
                if (submittedJobs[startIndex])
                    throw new InvalidOperationException(
                        $"The submission output contains duplicate markers for job index {startIndex}.");

                currentJobIndex = startIndex;
                currentJobId = null;
                continue;
            }

            if (TryParseMarker(rawLine, "__end_", out var endIndex))
            {
                if (currentJobIndex != endIndex)
                    throw new InvalidOperationException(
                        $"The submission output ended job index {endIndex} while " +
                        $"job index {currentJobIndex?.ToString() ?? "none"} was active.");
                if (string.IsNullOrWhiteSpace(currentJobId))
                    throw new InvalidOperationException(
                        $"The submission output contains no job ID for job index {endIndex}.");

                jobIds[endIndex] = currentJobId;
                submittedJobs[endIndex] = true;
                currentJobIndex = null;
                currentJobId = null;
                continue;
            }

            if (currentJobIndex.HasValue)
            {
                if (currentJobId is not null)
                    throw new InvalidOperationException(
                        $"The submission output contains multiple job IDs for job index {currentJobIndex}.");

                currentJobId = rawLine;
            }
        }

        if (currentJobIndex.HasValue)
            throw new InvalidOperationException(
                $"The submission output is missing the end marker for job index {currentJobIndex}.");
        if (submittedJobs.Any(submitted => !submitted))
            throw new InvalidOperationException(
                $"The scheduler returned {submittedJobs.Count(submitted => submitted)} job IDs, " +
                $"but {jobCount} were expected.");

        return jobIds;
    }

    private static bool TryParseMarker(string line, string prefix, out int index)
    {
        index = -1;
        if (!line.StartsWith(prefix, StringComparison.Ordinal) ||
            !line.EndsWith("__", StringComparison.Ordinal))
        {
            return false;
        }

        var indexText = line[prefix.Length..^2];
        if (!int.TryParse(indexText, out index) || index < 0)
            throw new InvalidOperationException(
                $"The submission output contains an invalid marker '{line}'.");

        return true;
    }
}
