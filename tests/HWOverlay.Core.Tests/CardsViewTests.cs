using HWOverlay.Core.Settings;
using HWOverlay.Core.Views;
using static HWOverlay.Core.Tests.Build;

namespace HWOverlay.Core.Tests;

public class CardsViewTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);
    private static readonly AppSettings Settings = AppSettings.Default;
    private readonly CardsView _sut = new();

    private static DeviceSnapshot CpuAt(float temp, DateTimeOffset at)
        => Dev(Cpu, ("CPU Package", Quantity.Temperature, temp), ("CPU Total", Quantity.Load, 18), ("CPU Package", Quantity.Power, 84)) with { ReadAt = at };

    private GraphCard Feed(params float[] temps)
    {
        IReadOnlyList<Card> cards = [];
        for (int i = 0; i < temps.Length; i++)
            cards = _sut.Build(Snap(CpuAt(temps[i], T0.AddSeconds(i))), Settings, T0.AddSeconds(i));
        return Assert.IsType<GraphCard>(Assert.Single(cards));
    }

    [Fact]
    public void Real_pc_gives_three_cards()
    {
        IReadOnlyList<Card> cards = _sut.Build(Fixture.Snapshot(), Settings, default);
        GraphCard cpu = Assert.IsType<GraphCard>(cards[0]);
        Assert.Equal(("CPU temperature, last 60 s", Accent.Blue, "38°C", "3%", "17 W"),
            (cpu.Title, cpu.Accent, cpu.Main.Text, cpu.Load!.Text, cpu.Power!.Text));
        GraphCard gpu = Assert.IsType<GraphCard>(cards[1]);
        Assert.Equal(("GTX 1650 temperature, last 60 s", Accent.Teal, "41°C"), (gpu.Title, gpu.Accent, gpu.Main.Text));
        ListCard list = Assert.IsType<ListCard>(cards[2]);
        Assert.Equal(
        [
            "Memory: 33.3 / 64 GB",
            "Fans: 1839 / 1190 / 1065",
            "SSD / HDD: 37°C / 35°C",
            "Network: ↓ 2.6 KB/s / ↑ 1.2 KB/s",
        ], list.Rows.Select(r => $"{r.Label}: {string.Join(" / ", r.Values.Select(v => v.Text))}"));
        Assert.Equal(3, cards.Count);
    }

    [Fact]
    public void Flat_60_to_62_uses_twenty_degree_scale()
    {
        GraphCard card = Feed(60, 62);
        Assert.Equal(0.45, card.Line[0].Y, 0.001);
        Assert.Equal(0.55, card.Line[1].Y, 0.001);
    }

    [Fact]
    public void Wide_range_fills_the_scale()
    {
        GraphCard card = Feed(40, 80);
        Assert.Equal((0, 1), (card.Line[0].Y, card.Line[1].Y));
    }

    [Fact]
    public void Newest_point_is_at_the_right_edge()
    {
        GraphCard card = Feed(60, 61, 62, 63);
        Assert.Equal(1, card.Line[^1].X, 0.001);
        Assert.Equal(0.95, card.Line[0].X, 0.001);
    }

    [Fact]
    public void Slow_user_period_still_draws_a_line()
    {
        AppSettings slow = Settings with { Periods = PollPeriods.Default with { Fast = TimeSpan.FromSeconds(10) } };
        _sut.Build(Snap(CpuAt(60, T0)), slow, T0);
        DateTimeOffset t1 = T0.AddSeconds(10.2);
        Assert.Equal(2, Assert.IsType<GraphCard>(Assert.Single(_sut.Build(Snap(CpuAt(61, t1)), slow, t1))).Line.Count);
    }

    [Fact]
    public void Hot_cpu_is_critical() => Assert.Equal(Severity.Critical, Feed(96).Main.Severity);

    [Fact]
    public void Without_temperature_the_card_graphs_load()
    {
        Snapshot s = Snap(Dev(Cpu, ("CPU Total", Quantity.Load, 25)) with { ReadAt = T0 });
        GraphCard card = Assert.IsType<GraphCard>(Assert.Single(_sut.Build(s, Settings, T0)));
        Assert.Equal(("CPU load, last 60 s", "25%"), (card.Title, card.Main.Text));
        Assert.Null(card.Load);
        Assert.Equal(0.25, Assert.Single(card.Line).Y, 0.001);
    }

    [Fact]
    public void Graph_card_without_any_value_is_hidden()
        => Assert.Empty(_sut.Build(Snap(Dev(Cpu, ("Vcore", Quantity.Voltage, 1))), Settings, T0));

    [Fact]
    public void Losing_temperature_does_not_mix_it_with_load()
    {
        _sut.Build(Snap(CpuAt(60, T0)), Settings, T0);
        DateTimeOffset t1 = T0.AddSeconds(1);
        Snapshot s = Snap(Dev(Cpu, ("CPU Total", Quantity.Load, 25)) with { ReadAt = t1 });
        Assert.Single(Assert.IsType<GraphCard>(Assert.Single(_sut.Build(s, Settings, t1))).Line);
    }

    [Fact]
    public void Igpu_card_appears_only_when_listed()
    {
        Assert.DoesNotContain(_sut.Build(Fixture.Snapshot(), Settings, default).OfType<GraphCard>(), c => c.Title.StartsWith("UHD"));
        AppSettings with = Settings with { CardsItems = ["igpu", "cpu"] };
        GraphCard igpu = Assert.IsType<GraphCard>(new CardsView().Build(Fixture.Snapshot(), with, default)[0]);
        Assert.Equal(("UHD 770 load, last 60 s", Accent.Neutral), (igpu.Title, igpu.Accent));
    }

    [Fact]
    public void List_card_hidden_when_all_rows_empty()
        => Assert.DoesNotContain(_sut.Build(Snap(CpuAt(50, T0)), Settings, T0), c => c is ListCard);

    // ---- the marked graph

    private const string HotSpot = "/gpu-nvidia/0/temperature/2", Chipset = "/lpc/it8689e/0/temperature/1";

    private static AppSettings Marked(string category, string item, params string[] items)
        => Settings with { CardsGraphs = new() { [category] = item }, CardsItems = items.Length > 0 ? items : Settings.CardsItems };

    private static string[] Lines(GraphCard card) => [.. card.Extra.Select(e => $"{e.Label}: {e.Values[0].Text}")];

    [Fact]
    public void Marked_sensor_replaces_the_processor_graph()
    {
        GraphCard gpu = _sut.Build(Fixture.Snapshot(), Marked("gpu", HotSpot), default).OfType<GraphCard>().Single(c => c.Accent == Accent.Teal);
        Assert.Equal(("GPU Hot Spot, last 60 s", "52°C", "0%"), (gpu.Title, gpu.Main.Text, gpu.Load!.Text));
        Assert.Equal(["Temperature: 41°C"], Lines(gpu));
    }

    [Fact]
    public void Marked_power_moves_off_the_right_side()
    {
        GraphCard cpu = Assert.IsType<GraphCard>(_sut.Build(Fixture.Snapshot(), Marked("cpu", "power"), default)[0]);
        Assert.Equal(("CPU power, last 60 s", "17 W", "3%"), (cpu.Title, cpu.Main.Text, cpu.Load!.Text));
        Assert.Null(cpu.Power);
        Assert.Equal(["Temperature: 38°C"], Lines(cpu));
    }

    [Fact]
    public void Marked_board_sensor_gets_its_own_card()
    {
        AppSettings s = Marked("board", Chipset, "cpu", "board", "ram") with { CardsSensors = new() { ["board"] = [Chipset, "/lpc/it8689e/0/temperature/0"] } };
        IReadOnlyList<Card> cards = _sut.Build(Fixture.Snapshot(), s, default);
        GraphCard board = Assert.IsType<GraphCard>(cards[1]);
        Assert.Equal(("Chipset, last 60 s", Accent.Neutral, "33°C"), (board.Title, board.Accent, board.Main.Text));
        Assert.Empty(board.Extra);
        ListCard list = Assert.IsType<ListCard>(cards[2]);
        Assert.DoesNotContain(list.Rows, r => r.Label == "Chipset");
        Assert.Contains(list.Rows, r => r.Label == "System #1");
    }

    [Fact]
    public void Marked_item_is_drawn_even_when_not_chosen()
    {
        GraphCard board = _sut.Build(Fixture.Snapshot(), Marked("board", Chipset, "board"), default).OfType<GraphCard>().Single();
        Assert.Equal("Chipset, last 60 s", board.Title);
    }

    [Fact]
    public void Missing_marked_sensor_falls_back()
        => Assert.Equal("CPU temperature, last 60 s", Assert.IsType<GraphCard>(_sut.Build(Fixture.Snapshot(), Marked("cpu", "/gone/1"), default)[0]).Title);

    [Fact]
    public void Ready_made_value_of_another_category_is_not_a_graph()
        => Assert.DoesNotContain(_sut.Build(Fixture.Snapshot(), Marked("ram", "used"), default).OfType<GraphCard>(), c => c.Accent == Accent.Neutral);

    [Fact]
    public void Changing_the_mark_starts_a_new_line()
    {
        _sut.Build(Snap(CpuAt(60, T0)), Settings, T0);
        DateTimeOffset t1 = T0.AddSeconds(1);
        GraphCard card = Assert.IsType<GraphCard>(Assert.Single(_sut.Build(Snap(CpuAt(61, t1)), Marked("cpu", "power"), t1)));
        Assert.Single(card.Line);
    }

    [Fact]
    public void Disk_line_keeps_minute_old_points()
    {
        DeviceSnapshot Disk(float temp, DateTimeOffset at) => Dev(Ssd, ("Temperature", Quantity.Temperature, temp)) with { ReadAt = at };
        AppSettings s = Marked("disks", "/ssd/2/Temperature/0", "disks");
        _sut.Build(Snap(Disk(40, T0)), s, T0);
        DateTimeOffset t1 = T0.AddSeconds(59);
        GraphCard card = Assert.IsType<GraphCard>(_sut.Build(Snap(Disk(41, t1)), s, t1)[0]);
        Assert.Equal(2, card.Line.Count);
    }

    [Theory]
    [InlineData(Quantity.Load, 10, 20, 0, 100)]
    [InlineData(Quantity.Level, 50, 50, 0, 100)]
    [InlineData(Quantity.Temperature, 60, 62, 51, 71)]
    [InlineData(Quantity.Temperature, 40, 80, 40, 80)]
    [InlineData(Quantity.Clock, 1000, 1010, 954.75, 1055.25)]
    [InlineData(Quantity.Fan, 0, 0, -0.5, 0.5)]
    [InlineData(Quantity.Power, 100, 300, 100, 300)]
    public void Range_depends_on_the_quantity(Quantity quantity, float a, float b, double low, double high)
    {
        (double Low, double High) range = CardsView.Range(quantity, [a, b]);
        Assert.Equal(low, range.Low, 0.001);
        Assert.Equal(high, range.High, 0.001);
    }

    [Fact]
    public void Stale_hdd_temperature_is_muted()
    {
        Snapshot s = Snap(Dev(Hdd, ("Temperature", Quantity.Temperature, 31)) with { Stale = true });
        ListCard list = Assert.IsType<ListCard>(Assert.Single(_sut.Build(s, Settings, T0)));
        Assert.Equal("HDD", list.Rows[0].Label);
        Assert.Equal(new Cell("31°C", Severity.Muted), Assert.Single(list.Rows[0].Values));
    }
}
