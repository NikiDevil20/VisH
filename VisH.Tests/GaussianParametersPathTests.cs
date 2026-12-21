using VisH.Model.CalculationProperties;
using VisH.Model.GeneralUtils;
using Xunit;

namespace VisH.Tests;

public sealed class GaussianParametersPathTests
{
    [Fact]
    public void ResolveClusterCheckpointPath_CombinesClusterRootAndNormalizesSeparators()
    {
        var config = new Config
        {
            ClusterUsername = "niabe100",
            ClusterRechnungenPath = "/home/niabe100/Rechnungen"
        };

        var path = GaussianParameters.ResolveClusterCheckpointPath(
            @"water\S1\water_opt_2\gauss.chk",
            config);

        Assert.Equal(
            "/home/niabe100/Rechnungen/water/S1/water_opt_2/gauss.chk",
            path);
    }

    [Fact]
    public void ResolveClusterCheckpointPath_NormalizesAlreadyAbsoluteClusterPath()
    {
        var config = new Config
        {
            ClusterUsername = "niabe100",
            ClusterRechnungenPath = "/home/niabe100/Rechnungen"
        };

        var path = GaussianParameters.ResolveClusterCheckpointPath(
            @"\home\niabe100\Rechnungen\water\S1\water_opt_2\gauss.chk",
            config);

        Assert.Equal(
            "/home/niabe100/Rechnungen/water/S1/water_opt_2/gauss.chk",
            path);
    }
}
