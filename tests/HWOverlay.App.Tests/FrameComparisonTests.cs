using HWOverlay.App.Rendering;
using HWOverlay.Core.Views;

namespace HWOverlay.App.Tests;

public class FrameComparisonTests
{
    [Fact]
    public void Graph_motion_and_severity_changes_require_new_frames()
    {
        static Card[] Cards(double x, Severity severity = Severity.Normal) =>
            [new GraphCard("CPU", Accent.Blue, new Cell("40"), null, null, [(x, 0.5)], [("Power", [new Cell("20", severity)])])];

        Assert.True(FrameComparison.Same(Cards(1), Cards(1)));
        Assert.False(FrameComparison.Same(Cards(1), Cards(0.99)));
        Assert.False(FrameComparison.Same(Cards(1), Cards(1, Severity.Warning)));
    }

    [Fact]
    public void Static_labels_only_depend_on_values_when_they_affect_truncation()
    {
        static FullPage Page(string label, string value) => new([[new FullLine(label, new Cell(value), false)]], 0, 1);
        Assert.True(FullRenderer.SameLabels(Page("CPU", "9"), Page("CPU", "100")));
        Assert.False(FullRenderer.SameLabels(Page("CPU", "9"), Page("GPU", "9")));
        string longName = new('x', 100);
        Assert.False(FullRenderer.SameLabels(Page(longName, "9"), Page(longName, "100")));
    }

    [Fact]
    public void Minimal_compares_layout_and_values()
    {
        static MinimalRow[] Rows(bool sensor) => [new("CPU", [new Cell("40")], sensor)];
        Assert.True(FrameComparison.Same(Rows(false), Rows(false)));
        Assert.False(FrameComparison.Same(Rows(false), Rows(true)));
    }

    [Fact]
    public void Full_view_compares_visible_lines_and_footer()
    {
        static FullPage Page(string text, int count = 2) => new([[new FullLine("CPU", new Cell(text), false)]], 0, count);
        Assert.True(FrameComparison.Same(Page("40"), Page("40")));
        Assert.False(FrameComparison.Same(Page("40"), Page("41")));
        Assert.False(FrameComparison.Same(Page("40"), Page("40", 3)));
    }
}
