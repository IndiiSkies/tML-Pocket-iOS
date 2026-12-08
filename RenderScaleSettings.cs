using System.Globalization;

namespace RotatingArtLauncher;

internal static class RenderScaleSettings
{
    private const string Prefix = "Custom: ";

    internal static bool TryParseInput(string text, out double scale)
    {
        // Decimal keyboards use the user's separator. Accept either separator,
        // but never grouping, exponents, NaN or infinity.
        return double.TryParse(text.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out scale) && double.IsFinite(scale) && scale >= 0.5 && scale <= 3;
    }

    internal static bool TryRead(string setting, out double scale)
    {
        scale = 0;
        return setting.StartsWith(Prefix, StringComparison.Ordinal) && TryParseInput(setting[Prefix.Length..], out scale);
    }

    internal static string Store(double scale) => Prefix + scale.ToString(CultureInfo.InvariantCulture);
    internal static string Display(string setting) => TryRead(setting, out var scale)
        ? $"Custom: {scale.ToString(CultureInfo.CurrentCulture)}×" : setting;
}
