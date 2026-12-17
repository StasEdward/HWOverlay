using HWOverlay.Core;
using HWOverlay.Core.Views;

namespace HWOverlay.App.Rendering;

/// <summary>A few lines of monospaced text.</summary>
internal sealed class MinimalRenderer
{
    private const float FontSize = 16, Padding = 12, LineHeight = 22, CharWidth = FontSize * Theme.MonoAdvance;
    private const int LabelChars = 6, GapChars = 2, ValueChars = 8, NameChars = 44;

    // Temperature, load, clock and power keep their columns, so the text does not jump.
    private static readonly int[] ProcessorColumns = [5, 4, 8, 6];
    private int _widest;

    public void Reset() => _widest = 0;

    /// <summary>How many rows fit the height at scale 1.</summary>
    public static int RowsIn(double height) => (int)((height - Padding * 2) / LineHeight);

    public SizeD Measure(IReadOnlyList<MinimalRow> rows)
    {
        // Never shrinks on its own: a window anchored to the right edge would twitch.
        int label = LabelWidth(rows);
        _widest = Math.Max(_widest, rows.Count == 0 ? 0 : rows.Max(r => Columns(r, label)[^1]));
        return new SizeD(Math.Ceiling(Padding * 2 + _widest * CharWidth), Padding * 2 + rows.Count * LineHeight);
    }

    public static void Draw(Painter p, IReadOnlyList<MinimalRow> rows, SizeD size, double opacity)
    {
        p.FillRounded(0, 0, (float)size.Width, (float)size.Height, 10, Theme.Backdrop(opacity));
        int label = LabelWidth(rows);
        for (int i = 0; i < rows.Count; i++)
        {
            float baseline = Padding + i * LineHeight + 16;
            p.Text(rows[i].Label, Padding, baseline, Theme.Mono, FontSize, Theme.Secondary);
            int[] columns = Columns(rows[i], label);
            for (int c = 0; c < rows[i].Cells.Count; c++)
                p.Text(Shorten(rows[i].Cells[c].Text), Padding + columns[c] * CharWidth, baseline, Theme.Mono, FontSize, Theme.Of(rows[i].Cells[c].Severity));
        }
    }

    /// <summary>The label column fits the longest label, such as the model of a graphics card.</summary>
    private static int LabelWidth(IReadOnlyList<MinimalRow> rows) => Math.Max(LabelChars, rows.Count == 0 ? 0 : rows.Max(r => r.Label.Length) + GapChars);

    private static string Shorten(string text) => text.Length <= NameChars ? text : text[..(NameChars - 1)] + "…";

    /// <returns>Start of every cell in characters, then the end of the row.</returns>
    private static int[] Columns(MinimalRow row, int labelChars)
    {
        bool processor = row.IsProcessor && row.Cells.Count == ProcessorColumns.Length;
        var starts = new int[row.Cells.Count + 1];
        int at = labelChars;
        for (int i = 0; i < row.Cells.Count; i++)
        {
            starts[i] = at;
            int width = Shorten(row.Cells[i].Text).Length;
            if (processor)
                width = Math.Max(ProcessorColumns[i], width);
            else if (row.IsSensor && i == 0)
                width = Math.Max(ValueChars, width);
            at += width + (i < row.Cells.Count - 1 ? GapChars : 0);
        }
        starts[^1] = at;
        return starts;
    }
}
