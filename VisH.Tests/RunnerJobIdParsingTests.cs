using VisH.Model.CalculationUtils;
using Xunit;

namespace VisH.Tests;

public sealed class RunnerJobIdParsingTests
{
    [Fact]
    public void ParseJobIds_IgnoresTrailingNewlinesAndReturnsMarkedId()
    {
        var output = "__start_0__\n24885897.hpc-batch\n__end_0__\n";

        var jobIds = Runner.ParseJobIds(output, 1);

        Assert.Equal(["24885897.hpc-batch"], jobIds);
    }

    [Fact]
    public void ParseJobIds_ParsesMultipleMarkedIdsInOrder()
    {
        var output =
            "__start_0__\r\n24885897.hpc-batch\r\n__end_0__\r\n" +
            "__start_1__\r\n24885898.hpc-batch\r\n__end_1__\r\n";

        var jobIds = Runner.ParseJobIds(output, 2);

        Assert.Equal(["24885897.hpc-batch", "24885898.hpc-batch"], jobIds);
    }

    [Fact]
    public void ParseJobIds_ThrowsWhenSubmissionOutputHasNoEndMarker()
    {
        var output = "__start_0__\n24885897.hpc-batch\n";

        var exception = Assert.Throws<InvalidOperationException>(
            () => Runner.ParseJobIds(output, 1));

        Assert.Contains("missing the end marker", exception.Message);
    }

    [Fact]
    public void ParseJobIds_ThrowsWhenMarkedBlockHasNoJobId()
    {
        var output = "__start_0__\n__end_0__\n";

        var exception = Assert.Throws<InvalidOperationException>(
            () => Runner.ParseJobIds(output, 1));

        Assert.Contains("contains no job ID", exception.Message);
    }

    [Fact]
    public void ParseJobIds_ThrowsWhenSchedulerReturnsUnexpectedJobCount()
    {
        var output = "__start_0__\n24885897.hpc-batch\n__end_0__\n";

        var exception = Assert.Throws<InvalidOperationException>(
            () => Runner.ParseJobIds(output, 2));

        Assert.Contains("1 job IDs, but 2 were expected", exception.Message);
    }
}
