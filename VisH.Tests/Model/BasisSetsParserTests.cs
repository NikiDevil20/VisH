using VisH.Model.Enums;
using Xunit;

namespace VisH.Tests;

public sealed class BasisSetsParserTests
{
    [Theory]
    [InlineData(BasisSets._6_31G, "6-31G")]
    [InlineData(BasisSets._6_31plusGdp, "6-31+G(d,p)")]
    [InlineData(BasisSets.cc_pVDZ, "cc-pVDZ")]
    public void ToString_ReturnsCanonicalBasisSetName(BasisSets basisSet, string expected)
    {
        Assert.Equal(expected, BasisSetsParser.ToString(basisSet));
        Assert.Equal(expected, BasisSetsParser.ToGaussianString(basisSet));
    }

    [Fact]
    public void Parse_AcceptsCanonicalGaussianName()
    {
        Assert.Equal(BasisSets._6_31plusGdp, BasisSetsParser.Parse("6-31+G(d,p)"));
    }
}
