using System.Text.Json;
using VisH.Model.CalculationProperties;
using VisH.Model.CalculationUtils;
using VisH.Model.Enums;
using VisH.Model.GeneralUtils;
using Xunit;

namespace VisH.Tests;

public sealed class KeywordSelectorSolventTests
{
    [Theory]
    [InlineData(SolvationModels.PCM, "SCRF=(PCM,Solvent=Chloroform)")]
    [InlineData(SolvationModels.SMD, "SCRF=(SMD,Solvent=Chloroform)")]
    public void GetKeywordsUsesSelectedSolvationModel(
        SolvationModels model,
        string expectedKeyword)
    {
        var parameters = CreateParameters(Solvents.Chloroform, model);

        var keywords = new KeywordSelector().GetKeywords(parameters);

        Assert.Contains(expectedKeyword, keywords["keywords"]);
        Assert.DoesNotContain("EmpiricalDispersion=GD3BJ", keywords["keywords"]);
        Assert.Contains("SCRF=Check", keywords["linkKeywords"]);
    }

    [Fact]
    public void GetKeywordsOmitsSolvationWhenNoSolventIsSelected()
    {
        var parameters = CreateParameters(Solvents.None, SolvationModels.PCM);

        var keywords = new KeywordSelector().GetKeywords(parameters);

        Assert.DoesNotContain("SCRF=", keywords["keywords"]);
        Assert.DoesNotContain("SCRF=Check", keywords["linkKeywords"]);
        Assert.DoesNotContain("EmpiricalDispersion=GD3BJ", keywords["keywords"]);
    }

    [Fact]
    public void ExistingGaussianParametersJsonDefaultsToSmd()
    {
        var parameters = JsonSerializer.Deserialize<GaussianParameters>("{}");

        Assert.NotNull(parameters);
        Assert.Equal(SolvationModels.SMD, parameters.SolvationModel);
    }

    private static BundledConstructionParameters CreateParameters(
        Solvents solvent,
        SolvationModels model) =>
        new(
            MoleculeName: "TestMolecule",
            SmilesString: "O",
            Charge: "0",
            State: State.S0,
            Memory: 8,
            NProcs: 2,
            Functional: Functionals.wB97XD,
            BasisSet: BasisSets.def2svp,
            JobType: JobTypes.GeometryOptimization,
            Solvent: solvent,
            MaxWalltime: TimeSpan.FromHours(1),
            GeometryOptimizationJobId: null,
            GeometryAtoms: null,
            OptionalKeywords: null,
            DispersionCorrection: null,
            ScanContext: null,
            SolvationModel: model);
}
