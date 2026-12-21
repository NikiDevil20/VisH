using System.IO;
using System.Text.Json;

namespace VisH.Model.Workflow;

public sealed class JsonWorkflowRepository : IWorkflowRepository
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _rootDirectory;
    private readonly string? _manifestFileName;

    public JsonWorkflowRepository(
        string rootDirectory,
        string? manifestFileName = null)
    {
        _rootDirectory = rootDirectory;
        _manifestFileName = manifestFileName;
    }

    public void Save(CalculationWorkflow workflow)
    {
        ArgumentNullException.ThrowIfNull(workflow);
        Directory.CreateDirectory(_rootDirectory);
        var path = GetPath(workflow.WorkflowId);
        File.WriteAllText(path, JsonSerializer.Serialize(workflow, Options));
    }

    public CalculationWorkflow Load(string workflowId)
    {
        if (string.IsNullOrWhiteSpace(workflowId))
            throw new ArgumentException("Workflow ID is required.", nameof(workflowId));

        var path = GetPath(workflowId);
        if (!File.Exists(path))
            throw new FileNotFoundException("Workflow manifest was not found.", path);

        return JsonSerializer.Deserialize<CalculationWorkflow>(
                   File.ReadAllText(path), Options)
               ?? throw new InvalidOperationException("Workflow manifest is invalid.");
    }

    public CalculationWorkflow Load()
    {
        if (string.IsNullOrWhiteSpace(_manifestFileName))
            throw new InvalidOperationException(
                "Loading without a workflow ID requires a fixed manifest file name.");

        var path = Path.Combine(_rootDirectory, _manifestFileName);
        if (!File.Exists(path))
            throw new FileNotFoundException("Workflow manifest was not found.", path);

        return JsonSerializer.Deserialize<CalculationWorkflow>(
                   File.ReadAllText(path), Options)
               ?? throw new InvalidOperationException("Workflow manifest is invalid.");
    }

    private string GetPath(string workflowId) =>
        Path.Combine(_rootDirectory, _manifestFileName ?? $"{workflowId}.json");
}
