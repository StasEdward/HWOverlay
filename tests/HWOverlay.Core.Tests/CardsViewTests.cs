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
        Assert.Equal(("CPU, температура за 60 с", Accent.Blue, "38°C", "3%", "17 Вт"),
            (cpu.Title, cpu.Accent, cpu.Main.Text, cpu.Load!.Text, cpu.Power!.Text));
        GraphCard gpu = Assert.IsType<GraphCard>(cards[1]);
        Assert.Equal(("GPU, температура за 60 с", Accent.Teal, "41°C"), (gpu.Title, gpu.Accent, gpu.Main.Text));
        ListCard list = Assert.IsType<ListCard>(cards[2]);
        Assert.Equal(
        [
            "Память: 33.3 / 64 ГБ",
            "Вентиляторы: 1839 / 1190 / 1065",
            "SSD / HDD: 37°C / 35°C",
            "Сеть: ↓ 2.6 КБ/с / ↑ 1.2 КБ/с",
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
        Assert.Equal(("CPU, загрузка за 60 с", "25%"), (card.Title, card.Main.Text));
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
        Assert.DoesNotContain(_sut.Build(Fixture.Snapshot(), Settings, default).OfType<GraphCard>(), c => c.Title.StartsWith("iGPU"));
        AppSettings with = Settings with { CardsItems = ["igpu", "cpu"] };
        GraphCard igpu = Assert.IsType<GraphCard>(new CardsView().Build(Fixture.Snapshot(), with, default)[0]);
        Assert.Equal(("iGPU, загрузка за 60 с", Accent.Neutral), (igpu.Title, igpu.Accent));
    }

    [Fact]
    public void List_card_hidden_when_all_rows_empty()
        => Assert.DoesNotContain(_sut.Build(Snap(CpuAt(50, T0)), Settings, T0), c => c is ListCard);

    [Fact]
    public void Stale_hdd_temperature_is_muted()
    {
        Snapshot s = Snap(Dev(Hdd, ("Temperature", Quantity.Temperature, 31)) with { Stale = true });
        ListCard list = Assert.IsType<ListCard>(Assert.Single(_sut.Build(s, Settings, T0)));
        Assert.Equal("HDD", list.Rows[0].Label);
        Assert.Equal(new Cell("31°C", Severity.Muted), Assert.Single(list.Rows[0].Values));
    }
}
