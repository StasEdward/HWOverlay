using HWOverlay.Core.Views;

namespace HWOverlay.App.Rendering;

internal static class FrameComparison
{
    // Records compare their nested lists by reference. Compare their contents as well.
    public static bool Same(object previous, object current) => (previous, current) switch
    {
        (IReadOnlyList<MinimalRow> a, IReadOnlyList<MinimalRow> b) => SameItems(a, b, static (x, y) =>
            x.Label == y.Label && x.IsSensor == y.IsSensor && x.IsProcessor == y.IsProcessor && x.Cells.SequenceEqual(y.Cells)),
        (FullPage a, FullPage b) => a.Page == b.Page && a.PageCount == b.PageCount &&
            SameItems(a.Columns, b.Columns, static (x, y) => x.SequenceEqual(y)),
        (IReadOnlyList<Card> a, IReadOnlyList<Card> b) => SameItems(a, b, SameCard),
        _ => Equals(previous, current),
    };

    private static bool SameCard(Card previous, Card current) => (previous, current) switch
    {
        (GraphCard a, GraphCard b) => a.Title == b.Title && a.Accent == b.Accent && a.Main == b.Main &&
            a.Load == b.Load && a.Power == b.Power && a.Line.SequenceEqual(b.Line) && SameItems(a.Extra, b.Extra, SameRow),
        (ConnectorCard a, ConnectorCard b) => a.Title == b.Title && a.Total == b.Total && a.Power == b.Power &&
            a.Limit == b.Limit && a.Pins.SequenceEqual(b.Pins),
        (ListCard a, ListCard b) => SameItems(a.Rows, b.Rows, SameRow),
        _ => false,
    };

    private static bool SameRow((string Label, IReadOnlyList<Cell> Values) a, (string Label, IReadOnlyList<Cell> Values) b)
        => a.Label == b.Label && a.Values.SequenceEqual(b.Values);

    private static bool SameItems<T>(IReadOnlyList<T> a, IReadOnlyList<T> b, Func<T, T, bool> same)
    {
        if (a.Count != b.Count)
            return false;
        for (int i = 0; i < a.Count; i++)
            if (!same(a[i], b[i]))
                return false;
        return true;
    }
}
