using System.Globalization;
using System.Windows;
using System.Windows.Data;
using VisH.Model.Enums;

namespace VisH.Model.GeneralUtils;

public static class FunctionalsParser
{
    private static readonly IReadOnlyDictionary<Functionals, string> FunctionalNames =
        new Dictionary<Functionals, string>
        {
            [Functionals.B3LYP] = "B3LYP",
            [Functionals.PBE1PBE] = "PBE1PBE",
            [Functionals.wB97XD] = "wB97XD",
            [Functionals.M06] = "M06",
            [Functionals.M062X] = "M062X",
            [Functionals.CAM_B3LYP] = "CAM-B3LYP"
        };

    private static readonly IReadOnlyDictionary<string, Functionals> FunctionalsByName =
        FunctionalNames.ToDictionary(
            pair => pair.Value,
            pair => pair.Key,
            StringComparer.OrdinalIgnoreCase);

    public static string ToString(Functionals functional)
    {
        return FunctionalNames[functional];
    }

    public static string ToGaussianString(Functionals functional)
    {
        return ToString(functional);
    }

    public static Functionals Parse(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("Value cannot be null or empty", nameof(value));
        }

        if (TryParse(value, out var functional))
        {
            return functional;
        }

        throw new ArgumentException($"Unknown functional: {value}", nameof(value));
    }

    public static bool TryParse(string? value, out Functionals result)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            result = default;
            return false;
        }

        var trimmedValue = value.Trim();
        if (FunctionalsByName.TryGetValue(trimmedValue, out result))
        {
            return true;
        }

        if (Enum.TryParse(trimmedValue, ignoreCase: true, out result)
            && Enum.IsDefined(result))
        {
            return true;
        }

        result = default;
        return false;
    }
}

[ValueConversion(typeof(Functionals), typeof(string))]
public sealed class FunctionalToStringConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is Functionals functional)
        {
            return FunctionalsParser.ToString(functional);
        }

        if (value is string str && FunctionalsParser.TryParse(str, out var parsed))
        {
            return FunctionalsParser.ToString(parsed);
        }

        return value?.ToString();
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is string str && FunctionalsParser.TryParse(str, out var functional))
        {
            return functional;
        }

        if (value is Functionals f)
        {
            return f;
        }

        return DependencyProperty.UnsetValue;
    }
}
