using HWOverlay.Core.Settings;
using HWOverlay.Core.Views;
using static HWOverlay.Core.Tests.Build;

namespace HWOverlay.Core.Tests;

public class ConnectorTests
{
    private static readonly AppSettings Settings = AppSettings.Default;

    /// <summary>Sensor names as LibreHardwareMonitorLib 0.9.6 gives them on ASUS ROG Astral cards.</summary>
    private static Snapshot Astral(params float[] pins)
    {
        var readings = pins.Select((a, i) => ($"12VHPWR Pin {i + 1}", Quantity.Current, a)).ToList();
        readings.Add(("12VHPWR Connector", Quantity.Current, pins.Sum()));
        readings.Add(("12VHPWR Connector", Quantity.Power, pins.Sum() * 12));
        readings.Add(("12VHPWR Pin 1", Quantity.Voltage, 12f));
        return Snap(Dev(Gpu, [.. readings]));
    }

    private static ConnectorCard? Card(Snapshot s) => new CardsView().Build(s, Settings, default).OfType<ConnectorCard>().SingleOrDefault();

    private static MinimalRow? Row(Snapshot s) => MinimalView.Build(s, Settings).SingleOrDefault(r => r.Label == "12V");

    [Fact]
    public void Even_load_is_normal()
    {
        ConnectorCard card = Card(Astral(8.2f, 8.3f, 8.1f, 8.3f, 8.2f, 8.1f))!;
        Assert.Equal(new Cell("Разъём 12V-2x6"), card.Title);
        Assert.Equal("49.2 А", card.Total.Text);
        Assert.Equal("590 Вт", card.Power!.Text);
        Assert.Equal(["8.2", "8.3", "8.1", "8.3", "8.2", "8.1"], card.Pins.Select(p => p.Value.Text));
        Assert.All(card.Pins, p => Assert.Equal(Severity.Normal, p.Value.Severity));
    }

    [Fact]
    public void Pin_at_the_cable_limit_is_critical()
    {
        ConnectorCard card = Card(Astral(9.2f, 8, 8, 8, 8, 8))!;
        Assert.Equal(new Cell("12V-2x6: перегрузка контакта", Severity.Critical), card.Title);
        Assert.Equal(Severity.Critical, card.Pins[0].Value.Severity);
        Assert.Equal(Severity.Normal, card.Pins[1].Value.Severity);
    }

    [Fact]
    public void Overloaded_pin_wins_over_imbalance()
        => Assert.Equal(Severity.Critical, Card(Astral(20, 2, 2, 2, 2, 2))!.Title.Severity);

    [Theory]
    [InlineData(0, 6f, 3f)]     // one pin carries far more than its share
    [InlineData(0, 0.2f, 5f)]   // one pin has almost lost contact
    public void Uneven_load_is_a_warning(int pin, float odd, float others)
    {
        float[] pins = [others, others, others, others, others, others];
        pins[pin] = odd;
        ConnectorCard card = Card(Astral(pins))!;
        Assert.Equal(new Cell("12V-2x6: перекос нагрузки", Severity.Warning), card.Title);
        Assert.Equal(Severity.Warning, card.Pins[pin].Value.Severity);
        Assert.All(card.Pins.Where((_, i) => i != pin), p => Assert.Equal(Severity.Normal, p.Value.Severity));
    }

    [Fact]
    public void Imbalance_is_ignored_at_light_load()
        => Assert.Equal(Severity.Normal, Card(Astral(1.2f, 0.2f, 0.4f, 0.5f, 0.3f, 0.4f))!.Title.Severity);

    [Fact]
    public void Limit_line_and_bars_share_one_scale()
    {
        ConnectorCard card = Card(Astral(9.2f, 4.6f, 5, 5, 5, 5))!;
        Assert.Equal(card.Limit, card.Pins[0].Fill, 0.001);
        Assert.Equal(card.Limit / 2, card.Pins[1].Fill, 0.001);
        Assert.Equal(1, Card(Astral(30, 5, 5, 5, 5, 5))!.Pins[0].Fill);
    }

    [Fact]
    public void Minimal_row_shows_total_power_and_worst_pin()
    {
        MinimalRow row = Row(Astral(9.5f, 8, 8, 8, 8, 8))!;
        Assert.Equal(
            [new Cell("49.5 А"), new Cell("594 Вт"), new Cell("макс 9.5 А", Severity.Critical)],
            row.Cells);
    }

    [Fact]
    public void Lost_contact_is_visible_in_the_minimal_row()
        => Assert.Equal(Severity.Warning, Row(Astral(0.2f, 5, 5, 5, 5, 5))!.Cells[^1].Severity);

    [Fact]
    public void Card_without_the_sensor_shows_nothing()
    {
        Assert.Null(Card(Fixture.Snapshot()));
        Assert.Null(Row(Fixture.Snapshot()));
    }

    [Fact]
    public void Connector_alone_still_polls_the_gpu()
        => Assert.Equal([Gpu.Id], KeyMetrics.RequiredDevices([Cpu, Gpu, Igpu], ["connector"]));

    [Fact]
    public void Full_view_marks_an_overloaded_pin()
    {
        IReadOnlyList<FullLine> lines = FullView.Build(Astral(9.5f, 8, 8, 8, 8, 8), Settings, 100, 1, 0).Columns[0];
        Assert.Equal(Severity.Critical, lines.Single(l => l.Text == "12VHPWR Pin 1" && l.Value!.Text == "9.5 А").Value!.Severity);
        Assert.Equal(Severity.Normal, lines.Single(l => l.Text == "12VHPWR Connector" && l.Value!.Text == "49.5 А").Value!.Severity);
    }

    [Fact]
    public void Limits_can_be_changed_in_settings()
    {
        AppSettings strict = Settings with { Thresholds = new(Settings.Thresholds) { ["pin"] = new Threshold(5, 6) } };
        ConnectorCard card = new CardsView().Build(Astral(6, 5.5f, 4, 4, 4, 4), strict, default).OfType<ConnectorCard>().Single();
        Assert.Equal([Severity.Critical, Severity.Warning, Severity.Normal], card.Pins.Take(3).Select(p => p.Value.Severity));
    }
}
