namespace HWOverlay.Core;

/// <summary>Cards in lines of a number of columns: left to right, then down; a line is as tall as its tallest card.</summary>
public static class CardGrid
{
    /// <returns>The top left corner of every item, and the size of the whole grid.</returns>
    public static (IReadOnlyList<PointD> At, SizeD Size) Place(IReadOnlyList<SizeD> items, int columns, double gap)
    {
        if (items.Count == 0)
            return ([], new SizeD(0, 0));
        columns = Math.Clamp(columns, 1, items.Count);
        double width = items.Max(i => i.Width);
        var at = new List<PointD>(items.Count);
        double y = 0;
        for (int line = 0; line * columns < items.Count; line++)
        {
            double height = 0;
            int start = line * columns;
            for (int i = 0; i < columns && start + i < items.Count; i++)
            {
                at.Add(new PointD(i * (width + gap), y));
                height = Math.Max(height, items[start + i].Height);
            }
            y += height + gap;
        }
        return (at, new SizeD(columns * width + (columns - 1) * gap, y - gap));
    }

    /// <summary>The number of columns whose width is nearest to the given one.</summary>
    public static int ColumnsForWidth(double width, double itemWidth, double gap, int count)
        => Math.Clamp((int)Math.Round((width + gap) / (itemWidth + gap)), 1, Math.Max(1, count));

    /// <summary>The number of columns whose height is nearest to the given one.</summary>
    public static int ColumnsForHeight(IReadOnlyList<SizeD> items, double height, double gap)
        => Enumerable.Range(1, Math.Max(1, items.Count)).MinBy(c => Math.Abs(Place(items, c, gap).Size.Height - height));
}
