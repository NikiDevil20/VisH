using VisH.Model.Enums;
using VisH.Model.GeneralUtils;
using Xunit;

namespace VisH.Tests;

public sealed class FunctionalsParserTests
{
    [Theory]
    [InlineData(Functionals.B3LYP, "B3LYP")]
    [InlineData(Functionals.CAM_B3LYP, "CAM-B3LYP")]
    public void ToString_ReturnsCanonicalFunctionalName(Functionals functional, string expected)
    {
        Assert.Equal(expected, FunctionalsParser.ToString(functional));
        Assert.Equal(expected, FunctionalsParser.ToGaussianString(functional));
    }

    [Fact]
    public void Parse_AcceptsCanonicalGaussianName()
    {
        Assert.Equal(Functionals.CAM_B3LYP, FunctionalsParser.Parse("CAM-B3LYP"));
    }
}
