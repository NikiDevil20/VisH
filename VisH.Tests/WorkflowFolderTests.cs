using VisH.Model.Workflow;
using VisH.Model.PostRun;
using Xunit;

namespace VisH.Tests;

public sealed class WorkflowFolderTests
{
    [Fact]
    public void WorkflowFoldersIncrementPerMoleculeAndType()
    {
        var root = Path.Combine(
            Path.GetTempPath(),
            "vish-workflow-folder-tests",
            Guid.NewGuid().ToString("N"));
        try
        {
            var allocator = new WorkflowFolderAllocator(root);

            var first = allocator.CreateNext("water", "Fluorescence");
            var second = allocator.CreateNext("water", "Fluorescence");
            var otherMolecule = allocator.CreateNext("ethanol", "Fluorescence");

            Assert.Equal("fluorescence_01", first.Name);
            Assert.Equal("fluorescence_02", second.Name);
            Assert.Equal("fluorescence_01", otherMolecule.Name);
            Assert.True(Directory.Exists(first.Path));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void WorkflowRepositoryStoresManifestInWorkflowFolder()
    {
        var root = Path.Combine(
            Path.GetTempPath(),
            "vish-workflow-manifest-tests",
            Guid.NewGuid().ToString("N"));
        try
        {
            var repository = new JsonWorkflowRepository(root, "workflow.json");
            var workflow = new CalculationWorkflow
            {
                WorkflowId = "fluorescence-id",
                WorkflowType = "Emission",
                MoleculeName = "water",
                WorkflowFolderName = "fluorescence_01",
                State = WorkflowState.Running,
                Nodes =
                [
                    new WorkflowNode
                    {
                        NodeId = "optimization",
                        JobId = "job-1",
                        State = WorkflowNodeState.Submitted,
                        CalculationResults = new Results
                        {
                            ScfEnergies = [-76.3]
                        }
                    }
                ]
            };

            repository.Save(workflow);
            var loaded = repository.Load();

            Assert.True(File.Exists(Path.Combine(root, "workflow.json")));
            Assert.Equal("fluorescence-id", loaded.WorkflowId);
            Assert.Equal("fluorescence_01", loaded.WorkflowFolderName);
            Assert.Equal("job-1", Assert.Single(loaded.Nodes).JobId);
            Assert.Equal(
                -76.3,
                Assert.Single(loaded.Nodes).CalculationResults?.ScfEnergies.Single());
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }
}
