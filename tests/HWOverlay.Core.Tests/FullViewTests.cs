using HWOverlay.Core.Settings;
using HWOverlay.Core.Views;
using static HWOverlay.Core.Tests.Build;

namespace HWOverlay.Core.Tests;

public class FullViewTests
{
    private static readonly AppSettings Settings = AppSettings.Default;

    private static List<FullPage> AllPages(Snapshot s, int rows, int columns)
    {
        FullPage first = FullView.Build(s, Settings, rows, columns, 0);
        return [.. Enumerable.Range(0, first.PageCount).Select(i => FullView.Build(s, Settings, rows, columns, i))];
    }

    private static IEnumerable<string> Values(IEnumerable<FullPage> pages)
        => pages.SelectMany(p => p.Columns).SelectMany(c => c).Where(l => !l.IsHeader).Select(l => l.Text);

    [Fact]
    public void Every_reading_appears_exactly_once_across_pages()
    {
        Snapshot pc = Fixture.Snapshot();
        List<FullPage> pages = AllPages(pc, 40, 3);
        Assert.True(pages.Count > 1);
        Assert.Equal(pc.Devices.SelectMany(d => d.Readings).Select(r => r.Name).Order(), Values(pages).Order());
    }

    [Theory]
    [InlineData(40, 3)]
    [InlineData(7, 2)]
    [InlineData(2, 1)]
    public void Columns_fit_and_header_is_never_last(int rows, int columns)
    {
        foreach (FullPage page in AllPages(Fixture.Snapshot(), rows, columns))
        {
            Assert.InRange(page.Columns.Count, 1, columns);
            Assert.All(page.Columns, c =>
            {
                Assert.InRange(c.Count, 2, rows);
                Assert.True(c[0].IsHeader);
                Assert.False(c[^1].IsHeader);
            });
        }
    }

    [Fact]
    public void Continued_device_repeats_header()
    {
        Snapshot s = Snap(Dev(Cpu, ("a", Quantity.Load, 1), ("b", Quantity.Load, 2), ("c", Quantity.Load, 3)));
        FullPage page = FullView.Build(s, Settings, 3, 2, 0);
        Assert.Equal("CPU", page.Columns[0][0].Text);
        Assert.Equal("CPU (continued)", page.Columns[1][0].Text);
        Assert.Equal("c", page.Columns[1][1].Text);
    }

    [Fact]
    public void Unverified_voltage_has_question_mark()
    {
        FullPage page = FullView.Build(Fixture.Snapshot(), Settings, 1000, 1, 0);
        Assert.Equal("12.38 V ?", page.Columns[0].Single(l => l.Text == "+12V").Value!.Text);
        Assert.Equal("38°C", page.Columns[0].Single(l => l.Text == "CPU Package" && l.Value!.Text.EndsWith("°C")).Value!.Text);
    }

    [Theory]
    [InlineData(-5, 0)]
    [InlineData(999, 1)]
    public void Page_out_of_range_is_clamped(int asked, int expected)
    {
        Snapshot s = Snap(Dev(Cpu, ("a", Quantity.Load, 1), ("b", Quantity.Load, 2)));
        FullPage page = FullView.Build(s, Settings, 2, 1, asked);
        Assert.Equal((expected, 2), (page.Page, page.PageCount));
    }

    [Fact]
    public void Cached_layout_updates_values_and_handles_reordering_settings_and_resize()
    {
        var view = new FullView();
        Snapshot first = Snap(Dev(Cpu, ("a", Quantity.Temperature, 40), ("b", Quantity.Temperature, 50)));
        Snapshot second = Snap(Dev(Cpu, ("a", Quantity.Temperature, 92), ("b", Quantity.Temperature, 52)));
        FullPage original = view.Update(first, Settings, 3, 1, 0);
        Assert.Equal("92°C", view.Update(second, Settings, 3, 1, 0).Columns[0][1].Value!.Text);
        Assert.Equal("40°C", original.Columns[0][1].Value!.Text);
        Snapshot reordered = Snap(Dev(Cpu, ("b", Quantity.Temperature, 52), ("a", Quantity.Temperature, 92)));
        Assert.Equal("b", view.Update(reordered, Settings, 3, 1, 0).Columns[0][1].Text);
        Assert.Equal("a", view.Update(reordered, Settings, 2, 1, 1).Columns[0][1].Text);
        var hidden = Settings with { FullHidden = [reordered.Devices[0].Readings[0].Id] };
        Assert.Equal(1, view.Update(reordered, hidden, 2, 1, 1).PageCount);
    }

    [Fact]
    public void Empty_snapshot_gives_one_empty_page()
    {
        FullPage page = FullView.Build(Snap(), Settings, 40, 3, 0);
        Assert.Equal((0, 1, 0), (page.Page, page.PageCount, page.Columns.Count));
    }

    [Fact]
    public void Devices_are_ordered_by_kind()
    {
        Snapshot s = Snap(Dev(Nic, ("n", Quantity.Load, 1)), Dev(Ssd, ("s", Quantity.Load, 1)), Dev(Board, ("b", Quantity.Temperature, 30)), Dev(Cpu, ("c", Quantity.Load, 1)));
        Assert.Equal(["CPU", "Board", "SSD", "Ethernet"], FullView.Build(s, Settings, 100, 1, 0).Columns[0].Where(l => l.IsHeader).Select(l => l.Text));
    }

    [Fact]
    public void Colours_follow_thresholds_and_custom_names_apply()
    {
        Snapshot s = Snap(
            Dev(Cpu, ("CPU Package", Quantity.Temperature, 96), ("Distance", Quantity.Limit, 96)),
            Dev(Hdd, ("Temperature", Quantity.Temperature, 31)) with { Stale = true });
        AppSettings named = Settings with { SensorNames = new() { ["/intelcpu/0/Temperature/0"] = "Корпус" } };
        IReadOnlyList<FullLine> lines = FullView.Build(s, named, 100, 1, 0).Columns[0];
        Assert.Equal(new FullLine("Корпус", new Cell("96°C", Severity.Critical), false), lines[1]);
        Assert.Equal(Severity.Normal, lines[2].Value!.Severity);
        Assert.Equal(Severity.Muted, lines[4].Value!.Severity);
    }
}
