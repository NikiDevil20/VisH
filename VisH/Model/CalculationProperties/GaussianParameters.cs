using System.Text;
using System.Text.Json.Serialization;
using VisH.Model.CalculationUtils;
using VisH.Model.Enums;
using VisH.Model.GeneralUtils;

namespace VisH.Model.CalculationProperties;

public class GaussianParameters
{
    public Functionals Functional { get; set; }
    public BasisSets BasisSet { get; set; }
    public int Memory { get; set; }
    public int NProc { get; set; }
    public JobTypes Jobtype { get; set; }
    public Solvents Solvent { get; set; }
    public SolvationModels SolvationModel { get; set; } = SolvationModels.SMD;
    [JsonConverter(typeof(TimeSpanJsonConverter))]
    public TimeSpan MaxWalltime { get; set; }
    public string? Keywords { get; set; }
    public string? LinkKeywords { get; set; }
    public string? ScanContext { get; set; }
    public string? OldChkPath { get; set; }
    public string? DependencyJobId { get; set; }
    
    [JsonConstructor]
    public GaussianParameters()
    {
    }

    public GaussianParameters(
        BundledConstructionParameters bundledConstructionParameters)
    {
        Functional = bundledConstructionParameters.Functional;
        BasisSet = bundledConstructionParameters.BasisSet;
        Memory = bundledConstructionParameters.Memory;
        NProc = bundledConstructionParameters.NProcs;
        Jobtype = bundledConstructionParameters.JobType;
        Solvent = bundledConstructionParameters.Solvent;
        SolvationModel = bundledConstructionParameters.SolvationModel;
        MaxWalltime = bundledConstructionParameters.MaxWalltime;
        Keywords = null;
        LinkKeywords = null;
        ScanContext = null;
        OldChkPath = null;
        DependencyJobId = null;
    }
    
    public override string ToString()
    {
        var cfg = Config.Load();
        var sb = new StringBuilder();
        sb.AppendLine($"%NProcShared={NProc}");
        if (!string.IsNullOrWhiteSpace(OldChkPath))
        {
            sb.AppendLine($"%oldchk={ResolveClusterCheckpointPath(OldChkPath, cfg)}");
        }
        sb.AppendLine("%Chk=gauss.chk");
        sb.AppendLine($"%mem={Memory}GB");
        
        var routeBuilder = new StringBuilder();
        routeBuilder.Append($"#p {FunctionalsParser.ToGaussianString(Functional)} {BasisSetsParser.ToString(BasisSet)}");
        if (IsEddDensityCalculation)
        {
            routeBuilder.Append(Jobtype == JobTypes.SinglePoint
                ? " Density=SCF"
                : " Density=current");
        }
        if (!string.IsNullOrWhiteSpace(Keywords))
        {
            routeBuilder.Append($" {Keywords.Trim()}");
        }
        sb.AppendLine(routeBuilder.ToString());

        return sb.ToString();
    }

    public bool IsEddDensityCalculation { get; set; }

    public string ToLink()
    {
        var cfg = Config.Load();
        var sb = new StringBuilder();
        sb.AppendLine($"%NProcShared={NProc}");
        if (!string.IsNullOrWhiteSpace(OldChkPath))
        {
            sb.AppendLine($"%oldchk={ResolveClusterCheckpointPath(OldChkPath, cfg)}");
        }
        sb.AppendLine("%Chk=gauss.chk");
        sb.AppendLine($"%mem={Memory}GB");
        
        var routeBuilder = new StringBuilder();
        routeBuilder.Append($"#p {FunctionalsParser.ToGaussianString(Functional)} {BasisSetsParser.ToString(BasisSet)}");
        if (!string.IsNullOrWhiteSpace(LinkKeywords))
        {
            routeBuilder.Append($" {LinkKeywords.Trim()}");
        }
        sb.AppendLine(routeBuilder.ToString());

        return sb.ToString();
    }

    public static string ResolveClusterCheckpointPath(string oldChkPath, Config config)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(oldChkPath);
        ArgumentNullException.ThrowIfNull(config);

        var normalizedPath = oldChkPath.Replace('\\', '/');
        if (normalizedPath.StartsWith("/", StringComparison.Ordinal))
            return normalizedPath;

        var clusterBasePath = config.ClusterRechnungenPath
            .Replace('\\', '/')
            .TrimEnd('/');
        if (string.IsNullOrWhiteSpace(clusterBasePath))
        {
            clusterBasePath = $"/home/{config.ClusterUsername}";
        }
        else if (!clusterBasePath.StartsWith("/", StringComparison.Ordinal))
        {
            clusterBasePath = $"/home/{config.ClusterUsername}/{clusterBasePath.TrimStart('/')}";
        }

        return $"{clusterBasePath}/{normalizedPath.TrimStart('/')}";
    }

    public string GetScanContext()
    {
        return ScanContext ?? "";
    }

    public void AddKeywords(BundledConstructionParameters bundledParameters)
    {
        var keywordSelector = new KeywordSelector();
        var keywordsDict = keywordSelector.GetKeywords(bundledParameters);
        
        Keywords = string.IsNullOrWhiteSpace(keywordsDict["keywords"]) ? null : keywordsDict["keywords"];
        LinkKeywords = string.IsNullOrWhiteSpace(keywordsDict["linkKeywords"]) ? null : keywordsDict["linkKeywords"];
        ScanContext = string.IsNullOrWhiteSpace(keywordsDict["scanContext"]) ? null : keywordsDict["scanContext"];
    }
}