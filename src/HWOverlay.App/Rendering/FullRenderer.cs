using HWOverlay.Core;
using HWOverlay.Core.Views;

namespace HWOverlay.App.Rendering;

/// <summary>Every sensor as text in columns.</summary>
internal static class FullRenderer
{
    private const float FontSize = 14, LineHeight = 20, Padding = 16, ColumnWidth = 360, ColumnGap = 24, Footer = 26;
    private const float CharWidth = FontSize * Theme.MonoAdvance;
    private const double ScreenMargin = 16;

    /// <summary>How many rows and columns fit a monitor at the given scale.</summary>
    public static (int Rows, int Columns) Grid(RectD work, double scale)
    {
        double width = (work.Width - ScreenMargin * 2) / scale - Padding * 2;
        double height = (work.Height - ScreenMargin * 2) / scale - Padding * 2 - Footer;
        return (Math.Max(2, (int)(height / LineHeight)), Math.Max(1, (int)((width + ColumnGap) / (ColumnWidth + ColumnGap))));
    }

    public static SizeD Measure(FullPage page, int rows)
    {
        int columns = Math.Max(1, page.Columns.Count);
        bool paged = page.PageCount > 1;
        int used = paged ? rows : page.Columns.Select(c => c.Count).DefaultIfEmpty(1).Max();
        return new SizeD(
            Padding * 2 + columns * ColumnWidth + (columns - 1) * ColumnGap,
            Padding * 2 + used * LineHeight + (paged ? Footer : 0));
    }

    public static void Draw(Painter p, FullPage page, SizeD size, double opacity)
    {
        p.FillRounded(0, 0, (float)size.Width, (float)size.Height, 12, Theme.Backdrop(opacity));
        int chars = (int)(ColumnWidth / CharWidth);
        for (int c = 0; c < page.Columns.Count; c++)
        {
            float x = Padding + c * (ColumnWidth + ColumnGap);
            for (int r = 0; r < page.Columns[c].Count; r++)
            {
                FullLine line = page.Columns[c][r];
                float baseline = Padding + r * LineHeight + 14;
                if (line.Value is null)
                {
                    p.Text(Shorten(line.Text, chars), x, baseline, Theme.Mono, FontSize, Theme.Highlight, bold: true);
                    continue;
                }
                p.Text(Shorten(line.Text, chars - line.Value.Text.Length - 2), x, baseline, Theme.Mono, FontSize, Theme.Secondary);
                p.Text(line.Value.Text, x + ColumnWidth, baseline, Theme.Mono, FontSize, Theme.Of(line.Value.Severity), alignRight: true);
            }
        }
        if (page.PageCount > 1)
            p.Text($"страница {page.Page + 1} из {page.PageCount}", (float)size.Width - Padding, (float)size.Height - Padding,
                Theme.Mono, FontSize, Theme.Secondary, alignRight: true);
    }

    private static string Shorten(string text, int max) => text.Length <= max ? text : text[..Math.Max(1, max - 1)] + "…";
}
