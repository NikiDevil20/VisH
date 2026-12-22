using System.Globalization;
using System.Windows;
using System.Windows.Data;
using VisH.Model.Enums;

namespace VisH.Model.Enums;

public static class BasisSetsParser
{
    private static readonly IReadOnlyDictionary<BasisSets, string> BasisSetNames =
        new Dictionary<BasisSets, string>
        {
            [BasisSets.def2svp] = "def2svp",
            [BasisSets.def2tzvp] = "def2tzvp",
            [BasisSets.def2qzvp] = "def2qzvp",
            [BasisSets.cc_pVDZ] = "cc-pVDZ",
            [BasisSets.cc_pVTZ] = "cc-pVTZ",
            [BasisSets.cc_pVQZ] = "cc-pVQZ",
            [BasisSets.cc_pV5Z] = "cc-pV5Z",
            [BasisSets.cc_pV6Z] = "cc-pV6Z",
            [BasisSets._6_31G] = "6-31G",
            [BasisSets._6_31plusGdp] = "6-31+G(d,p)"
        };

    private static readonly IReadOnlyDictionary<string, BasisSets> BasisSetsByName =
        BasisSetNames.ToDictionary(
            pair => pair.Value,
            pair => pair.Key,
            StringComparer.OrdinalIgnoreCase);

    public static string ToString(BasisSets basisSet)
    {
        return BasisSetNames[basisSet];
    }

    public static string ToGaussianString(this BasisSets basisSet)
    {
        return ToString(basisSet);
    }

    public static string Parse(BasisSets basisSet)
    {
        return ToString(basisSet);
    }

    public static BasisSets Parse(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("Value cannot be null or empty", nameof(value));
        }

        if (TryParse(value, out var basisSet))
        {
            return basisSet;
        }

        throw new ArgumentException($"Unknown basis set: {value}", nameof(value));
    }

    public static bool TryParse(string? value, out BasisSets result)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            result = default;
            return false;
        }

        var trimmedValue = value.Trim();
        if (BasisSetsByName.TryGetValue(trimmedValue, out result))
        {
            return true;
        }

        var enumString = trimmedValue.Replace('-', '_');
        if (Enum.TryParse(enumString, ignoreCase: true, out result)
            && Enum.IsDefined(result))
        {
            return true;
        }

        result = default;
        return false;
    }

    public static BasisSets FromString(string value)
    {
        return Parse(value);
    }
}

public static class BasisSetParser
{
    public static string ToString(BasisSets basisSet) => BasisSetsParser.ToString(basisSet);
    public static string ToGaussianString(this BasisSets basisSet) => BasisSetsParser.ToGaussianString(basisSet);
    public static string Parse(BasisSets basisSet) => BasisSetsParser.Parse(basisSet);
    public static BasisSets Parse(string value) => BasisSetsParser.Parse(value);
    public static bool TryParse(string? value, out BasisSets result) => BasisSetsParser.TryParse(value, out result);
    public static BasisSets FromString(string value) => BasisSetsParser.FromString(value);
}

public static class BasisSetsHelper
{
    public static string ToString(BasisSets basisSet) => BasisSetsParser.ToString(basisSet);
    public static string ToGaussianString(this BasisSets basisSet) => BasisSetsParser.ToGaussianString(basisSet);
    public static string Parse(BasisSets basisSet) => BasisSetsParser.Parse(basisSet);
    public static BasisSets Parse(string value) => BasisSetsParser.Parse(value);
    public static bool TryParse(string? value, out BasisSets result) => BasisSetsParser.TryParse(value, out result);
    public static BasisSets FromString(string value) => BasisSetsParser.FromString(value);
}

[ValueConversion(typeof(BasisSets), typeof(string))]
public class BasisSetToStringConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is BasisSets basisSet)
        {
            return BasisSetsParser.ToString(basisSet);
        }

        if (value is string str && BasisSetsParser.TryParse(str, out var parsed))
        {
            return BasisSetsParser.ToString(parsed);
        }

        return value?.ToString();
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is string str && BasisSetsParser.TryParse(str, out var basisSet))
        {
            return basisSet;
        }

        if (value is BasisSets b)
        {
            return b;
        }

        return DependencyProperty.UnsetValue;
    }
}

[ValueConversion(typeof(BasisSets), typeof(string))]
public class BasisSetsConverter : BasisSetToStringConverter
{
}
