using System.Numerics;
using HWOverlay.Core;
using HWOverlay.Core.Views;

namespace HWOverlay.App.Rendering;

/// <summary>The "beautiful" view: cards in one column or side by side. Sizes are those of mockup B, which was drawn at half size.</summary>
internal static class CardsRenderer
{
    private const float Width = 600, GraphCardHeight = 308, Gap = 20, Radius = 32, Padding = 36, Right = Width - Padding;
    private const float RowHeight = 68, ListPadding = 18, ExtraHeight = 46, ExtraPadding = 14;
    private const float LineTop = 188, LineWidth = Right - Padding, LineHeight = 92;

    /// <param name="columns">Cards side by side; 1 is a single column.</param>
    public static SizeD Measure(IReadOnlyList<Card> cards, int columns = 1) => CardGrid.Place(Sizes(cards), columns, Gap).Size;

    /// <summary>The number of columns that fits a width at scale 1.</summary>
    public static int ColumnsForWidth(IReadOnlyList<Card> cards, double width) => CardGrid.ColumnsForWidth(width, Width, Gap, cards.Count);

    /// <summary>The number of columns that fits a height at scale 1.</summary>
    public static int ColumnsForHeight(IReadOnlyList<Card> cards, double height) => CardGrid.ColumnsForHeight(Sizes(cards), height, Gap);

    public static void Draw(Painter p, IReadOnlyList<Card> cards, int columns, double opacity, CardColors colors)
    {
        IReadOnlyList<PointD> places = CardGrid.Place(Sizes(cards), columns, Gap).At;
        for (int i = 0; i < cards.Count; i++)
        {
            p.Offset(places[i].X, places[i].Y);
            p.FillRounded(0, 0, Width, Height(cards[i]), Radius, Theme.Backdrop(opacity));
            if (cards[i] is GraphCard graph)
                DrawGraph(p, graph, 0, colors);
            else if (cards[i] is ConnectorCard connector)
                DrawConnector(p, connector, 0, colors);
            else if (cards[i] is ListCard list)
                DrawList(p, list, 0, colors);
        }
        p.Offset(0, 0);
    }

    private static SizeD[] Sizes(IReadOnlyList<Card> cards) => [.. cards.Select(c => new SizeD(Width, Height(c)))];

    private static float Height(Card card) => card switch
    {
        ListCard list => ListPadding * 2 + list.Rows.Count * RowHeight,
        GraphCard { Extra.Count: > 0 } graph => GraphCardHeight + graph.Extra.Count * ExtraHeight + ExtraPadding,
        _ => GraphCardHeight,
    };

    private static void DrawGraph(Painter p, GraphCard card, float y, CardColors c)
    {
        const float mainSize = 108, sideSize = 44, sideGap = 24;
        p.TextFit(card.Title, Padding, y + 56, Theme.Sans, 32, c.Label, LineWidth);

        Cell[] sides = [.. ((Cell?[])[card.Load, card.Power]).OfType<Cell>()];
        float side = y + 112, sideWidth = 0;
        foreach (Cell cell in sides)
        {
            sideWidth = Math.Max(sideWidth, p.Text(cell.Text, Right, side, Theme.Sans, sideSize, c.Of(cell.Severity), bold: true, alignRight: true));
            side += 56;
        }

        // A long value such as "4800 MHz" gets smaller rather than running into the values on the right.
        string main = card.Main.Text.Replace("°C", "°", StringComparison.Ordinal);
        float available = LineWidth + 6 - (sides.Length > 0 ? sideWidth + sideGap : 0), needed = p.Measure(main, Theme.Sans, mainSize, bold: true);
        float size = needed > available ? MathF.Floor(mainSize * available / needed) : mainSize;
        p.Text(main, Padding - 6, y + 160, Theme.Sans, size, c.Of(card.Main.Severity), bold: true);

        Vector2[] points = [.. card.Line.Select(q => new Vector2(Padding + (float)q.X * LineWidth, y + LineTop + (1 - (float)q.Y) * LineHeight))];
        p.Graph(points, y + LineTop + LineHeight, Theme.Of(card.Accent), 4);
        for (int i = 0; i < card.Extra.Count; i++)
            DrawRow(p, card.Extra[i].Label, card.Extra[i].Values, y + GraphCardHeight + i * ExtraHeight + 24, 26, 28, c);
    }

    private static void DrawConnector(Painter p, ConnectorCard card, float y, CardColors c)
    {
        const float barTop = 160, barHeight = 88, barGap = 18, totalSize = 64;
        p.Text(card.Title.Text, Padding, y + 56, Theme.Sans, 32, card.Title.Severity == Severity.Normal ? c.Label : c.Of(card.Title.Severity));
        p.Text(card.Total.Text, Padding - 3, y + 132, Theme.Sans, totalSize, c.Of(card.Total.Severity), bold: true);
        if (card.Power is not null)
            p.Text(card.Power.Text, Right, y + 132, Theme.Sans, 44, c.Of(card.Power.Severity), bold: true, alignRight: true);

        float width = (LineWidth - barGap * (card.Pins.Count - 1)) / card.Pins.Count;
        for (int i = 0; i < card.Pins.Count; i++)
        {
            PinBar pin = card.Pins[i];
            float x = Padding + i * (width + barGap), height = Math.Max(4, (float)pin.Fill * barHeight);
            p.FillRounded(x, y + barTop, width, barHeight, 6, Theme.Track);
            p.FillRounded(x, y + barTop + barHeight - height, width, height, Math.Min(6, height / 2),
                pin.Value.Severity == Severity.Normal ? Theme.Of(Accent.Teal) : Theme.Of(pin.Value.Severity));
            float textWidth = p.Measure(pin.Value.Text, Theme.Sans, 28, bold: true);
            p.Text(pin.Value.Text, x + (width - textWidth) / 2, y + 284, Theme.Sans, 28, c.Of(pin.Value.Severity), bold: true);
        }
        p.FillRounded(Padding, y + barTop + barHeight * (1 - (float)card.Limit) - 1, LineWidth, 2, 1, Theme.Secondary);
    }

    private static void DrawList(Painter p, ListCard card, float y, CardColors c)
    {
        for (int i = 0; i < card.Rows.Count; i++)
            DrawRow(p, card.Rows[i].Label, card.Rows[i].Values, y + ListPadding + i * RowHeight + 46, 32, 36, c);
    }

    /// <summary>Values on the right, the label in the space that is left.</summary>
    private static void DrawRow(Painter p, string label, IReadOnlyList<Cell> values, float baseline, float labelSize, float valueSize, CardColors c)
    {
        const float gap = 16, smallestLabel = 170;
        string separator = values[0].Text.StartsWith('↓') ? "  " : " / ";
        float available = LineWidth - Math.Min(smallestLabel, p.Measure(label, Theme.Sans, labelSize)) - gap;
        float needed = p.Measure(string.Join(separator, values.Select(v => v.Text)), Theme.Sans, valueSize, bold: true);
        float size = needed > available ? MathF.Floor(valueSize * available / needed) : valueSize;

        float x = Right;
        for (int v = values.Count - 1; v >= 0; v--)
        {
            x -= p.Text(values[v].Text, x, baseline, Theme.Sans, size, c.Of(values[v].Severity), bold: true, alignRight: true);
            if (v > 0)
                x -= p.Text(separator, x, baseline, Theme.Sans, size, c.Label, bold: true, alignRight: true);
        }
        p.TextFit(label, Padding, baseline, Theme.Sans, labelSize, c.Label, x - gap - Padding);
    }
}
