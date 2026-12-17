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
        p.FullLabels(page);
        for (int c = 0; c < page.Columns.Count; c++)
        {
            float right = Padding + c * (ColumnWidth + ColumnGap) + ColumnWidth;
            for (int r = 0; r < page.Columns[c].Count; r++)
                if (page.Columns[c][r].Value is { } cell)
                    p.Text(cell.Text, right, Padding + r * LineHeight + 14, Theme.Mono, FontSize, Theme.Of(cell.Severity), alignRight: true);
        }
        if (page.PageCount > 1)
            p.Text($"page {page.Page + 1} of {page.PageCount}", (float)size.Width - Padding, (float)size.Height - Padding,
                Theme.Mono, FontSize, Theme.Secondary, alignRight: true);
    }

    private static int Available(FullLine line) => (int)(ColumnWidth / CharWidth) - (line.Value is null ? 0 : line.Value.Text.Length + 2);

    public static bool SameLabels(FullPage a, FullPage b)
    {
        if (a.Columns.Count != b.Columns.Count)
            return false;
        for (int c = 0; c < a.Columns.Count; c++)
        {
            if (a.Columns[c].Count != b.Columns[c].Count)
                return false;
            for (int r = 0; r < a.Columns[c].Count; r++)
            {
                FullLine x = a.Columns[c][r], y = b.Columns[c][r];
                if (x.Text != y.Text || x.IsHeader != y.IsHeader ||
                    Math.Min(Available(x), x.Text.Length) != Math.Min(Available(y), y.Text.Length))
                    return false;
            }
        }
        return true;
    }

    public static void DrawLabels(Painter p, FullPage page)
    {
        for (int c = 0; c < page.Columns.Count; c++)
        {
            float x = Padding + c * (ColumnWidth + ColumnGap);
            for (int r = 0; r < page.Columns[c].Count; r++)
            {
                FullLine line = page.Columns[c][r];
                float baseline = Padding + r * LineHeight + 14;
                p.Text(Shorten(line.Text, Available(line)), x, baseline, Theme.Mono, FontSize,
                    line.IsHeader ? Theme.Highlight : Theme.Secondary, bold: line.IsHeader);
            }
        }
    }

    private static string Shorten(string text, int max) => text.Length <= max ? text : text[..Math.Max(1, max - 1)] + "…";
}
