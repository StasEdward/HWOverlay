using HWOverlay.Core.Views;
using Vortice.Mathematics;

namespace HWOverlay.App.Rendering;

internal static class Theme
{
    public const string Sans = "Segoe UI", Mono = "Consolas";

    /// <summary>Width of a Consolas character relative to the font size.</summary>
    public const float MonoAdvance = 0.5498f;

    public static readonly Color4 Text = Rgb(0xF1F3F5), Secondary = Rgb(0xB4BCC6), Highlight = Rgb(0x338CED), Track = Rgb(0xFFFFFF, 0.08), ArrangeFill = Rgb(0x338CED, 0.2);

    public static Color4 Backdrop(double opacity) => Rgb(0x15171C, opacity);

    public static Color4 Of(Severity severity) => severity switch
    {
        Severity.Warning => Rgb(0xFBB315),
        Severity.Critical => Rgb(0xDC3C3D),
        Severity.Muted => Secondary,
        _ => Text,
    };

    public static Color4 Of(Accent accent) => accent switch
    {
        Accent.Blue => Rgb(0x338CED),
        Accent.Teal => Rgb(0x00A888),
        _ => Rgb(0x8B93A0),
    };

    private static Color4 Rgb(int rgb, double alpha = 1)
        => new((rgb >> 16 & 255) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f, (float)alpha);
}
