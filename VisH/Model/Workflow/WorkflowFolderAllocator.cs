using System.IO;

namespace VisH.Model.Workflow;

public sealed record WorkflowFolderLocation(string Name, string Path);

public sealed class WorkflowFolderAllocator
{
    private readonly string _calculationsRoot;

    public WorkflowFolderAllocator(string calculationsRoot)
    {
        _calculationsRoot = calculationsRoot;
    }

    public WorkflowFolderLocation CreateNext(string moleculeName, string workflowType)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(moleculeName);
        ArgumentException.ThrowIfNullOrWhiteSpace(workflowType);

        var moleculeDirectory = Path.Combine(_calculationsRoot, moleculeName);
        Directory.CreateDirectory(moleculeDirectory);

        var prefix = $"{workflowType.ToLowerInvariant()}_";
        for (var index = 1; ; index++)
        {
            var folderName = $"{prefix}{index:D2}";
            var folderPath = Path.Combine(moleculeDirectory, folderName);
            if (Directory.Exists(folderPath))
                continue;

            Directory.CreateDirectory(folderPath);
            return new WorkflowFolderLocation(folderName, folderPath);
        }
    }
}
