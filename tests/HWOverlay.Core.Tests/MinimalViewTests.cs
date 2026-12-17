using HWOverlay.Core.Settings;
using HWOverlay.Core.Views;
using static HWOverlay.Core.Tests.Build;

namespace HWOverlay.Core.Tests;

public class MinimalViewTests
{
    private static readonly AppSettings Settings = AppSettings.Default;

    private static MinimalRow? Row(Snapshot s, string label, AppSettings? settings = null)
        => MinimalView.Build(s, settings ?? Settings).SingleOrDefault(r => r.Label == label);

    private static Snapshot CpuAt(float temp) => Snap(Dev(Cpu, ("CPU Package", Quantity.Temperature, temp)));

    [Fact]
    public void Real_pc_gives_the_expected_rows()
    {
        string[] rows = MinimalView.Build(Fixture.Snapshot(), Settings)
            .Select(r => $"{r.Label}: {string.Join(" | ", r.Cells.Select(c => c.Text))}").ToArray();
        Assert.Equal(
        [
            "CPU: 38°C | 3% | 5.5 GHz | 17 W",
            "GTX 1650: 41°C | 0% | 300 MHz | 8 W",
            "RAM: 33.3 / 64 GB",
            "FAN: CPU 1839 | SYS1 1190 | SYS2 1065",
            "SSD: 37°C | 37°C | 32°C",
        ], rows);
    }

    [Fact]
    public void Missing_power_omits_the_cell()
    {
        Snapshot s = Snap(Dev(Gpu, ("GPU Core", Quantity.Temperature, 55), ("GPU Core", Quantity.Load, 31)));
        Assert.Equal(["55°C", "31%"], Row(s, "GPU")!.Cells.Select(c => c.Text));
    }

    [Fact]
    public void Row_without_data_is_omitted() => Assert.Equal(["CPU"], MinimalView.Build(CpuAt(50), Settings).Select(r => r.Label));

    [Theory]
    [InlineData(84.9f, Severity.Normal)]
    [InlineData(86f, Severity.Warning)]
    [InlineData(95f, Severity.Critical)]
    public void Cpu_86_is_warning_95_is_critical(float temp, Severity expected)
        => Assert.Equal(expected, Row(CpuAt(temp), "CPU")!.Cells[0].Severity);

    [Fact]
    public void Stopped_known_fan_is_critical_zero()
    {
        Cell cell = Assert.Single(Row(Snap(Dev(Board, ("CPU Fan", Quantity.Fan, 0))), "FAN")!.Cells);
        Assert.Equal(new Cell("CPU 0", Severity.Critical), cell);
    }

    [Fact]
    public void Rows_follow_settings_order()
    {
        AppSettings s = Settings with { MinimalRows = ["ram", "CPU", "unknown", "net"] };
        Assert.Equal(["RAM", "CPU", "NET"], MinimalView.Build(Fixture.Snapshot(), s).Select(r => r.Label));
    }

    [Fact]
    public void Renamed_sensor_uses_custom_name()
    {
        AppSettings s = Settings with { SensorNames = new() { ["/motherboard/Fan/0"] = "Помпа" } };
        Assert.Equal("Помпа 1180", Row(Snap(Dev(Board, ("CPU Fan", Quantity.Fan, 1180))), "FAN", s)!.Cells[0].Text);
    }

    [Fact]
    public void Rows_that_do_not_fit_are_counted()
    {
        IReadOnlyList<MinimalRow> rows = MinimalView.Build(Fixture.Snapshot(), Settings);
        Assert.Same(rows, MinimalView.Cap(rows, 5));
        IReadOnlyList<MinimalRow> capped = MinimalView.Cap(rows, 3);
        Assert.Equal(["CPU", "GTX 1650", ""], capped.Select(r => r.Label));
        Assert.Equal("… 3 more", capped[2].Cells[0].Text);
    }

    [Fact]
    public void Stale_hdd_temperature_is_muted()
    {
        AppSettings s = Settings with { MinimalRows = ["hdd"] };
        Snapshot snap = Snap(Dev(Hdd, ("Temperature", Quantity.Temperature, 31)) with { Stale = true });
        Assert.Equal(new Cell("31°C", Severity.Muted), Assert.Single(Row(snap, "HDD", s)!.Cells));
    }
}
