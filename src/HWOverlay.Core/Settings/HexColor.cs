using System.Globalization;

namespace HWOverlay.Core.Settings;

/// <summary>Colours in the settings file, written as #RRGGBB.</summary>
public static class HexColor
{
    /// <returns>0xRRGGBB, or null when the text is not six hexadecimal digits with or without #.</returns>
    public static int? Parse(string? text)
    {
        ReadOnlySpan<char> digits = (text ?? "").AsSpan().Trim().TrimStart('#');
        return digits.Length == 6 && int.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int rgb) ? rgb : null;
    }

    public static string Format(int rgb) => $"#{rgb & 0xFFFFFF:X6}";
}
