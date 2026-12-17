using System.Text.Json.Serialization;

namespace HWOverlay.Core.Settings;

/// <param name="Monitor">Device name such as \\.\DISPLAY1, or null for the default monitor of the view.</param>
/// <param name="X">Position relative to the monitor's work area, in pixels; null for the default place.</param>
/// <param name="TextColor">Colour of all text, "#RRGGBB"; null for the built-in colours. Only the cards view uses it.</param>
/// <param name="Columns">Cards side by side, chosen by dragging a side of the panel; null is one column. Only the cards view uses it.</param>
public record ViewSettings(bool Enabled, string? Monitor, double? X, double? Y, double Scale, double Opacity,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TextColor = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Columns = null)
{
    internal ViewSettings Clamped() => this with
    {
        Scale = Math.Clamp(Scale, AppSettings.MinScale, AppSettings.MaxScale),
        Opacity = Math.Clamp(Opacity, 0, 1),
        Columns = Columns is { } c ? Math.Max(1, c) : null,
    };
}

public record Threshold(float Warn, float Critical);

public record AppSettings
{
    public const double MinScale = 0.5, MaxScale = 3;

    public required ViewSettings Minimal { get; init; }
    public required ViewSettings Cards { get; init; }
    public required ViewSettings Full { get; init; }

    /// <summary>Order and content of the minimal view: cpu, gpu, igpu, connector, board, ram, fan, ssd, hdd, net.</summary>
    public required string[] MinimalRows { get; init; }

    /// <summary>Order and content of the cards view: cpu, gpu, igpu, connector, board, ram, fan, disks, net.</summary>
    public required string[] CardsItems { get; init; }

    /// <summary>Choice inside the categories of the minimal view: ready-made values (temp, load, ...) and sensor ids. A missing category shows its defaults.</summary>
    public required Dictionary<string, string[]> MinimalSensors { get; init; }

    /// <summary>The same for the cards view.</summary>
    public required Dictionary<string, string[]> CardsSensors { get; init; }

    /// <summary>
    /// The graph of the cards view, by category: a ready-made value (temp, load, clock, power) or a sensor id.
    /// A missing category draws its temperature or load, as the processor and graphics cards always did.
    /// </summary>
    public required Dictionary<string, string> CardsGraphs { get; init; }

    /// <summary>Ids of sensors and whole devices the full view does not show.</summary>
    public required string[] FullHidden { get; init; }

    /// <summary>Rows and columns of the full view after it was resized with the mouse; null fills the screen.</summary>
    public int? FullRows { get; init; }

    public int? FullColumns { get; init; }

    /// <summary>Temperatures in °C per group: cpu, gpu, ssd, hdd. And pin: amperes per contact of the 12V-2x6 connector.</summary>
    public required Dictionary<string, Threshold> Thresholds { get; init; }

    public required Dictionary<string, string> Hotkeys { get; init; }
    public required PollPeriods Periods { get; init; }

    /// <summary>Custom names by sensor id.</summary>
    public required Dictionary<string, string> SensorNames { get; init; }

    /// <summary>Network adapter name, or null for the busiest one.</summary>
    public string? NetworkAdapter { get; init; }

    public static AppSettings Default { get; } = new()
    {
        Minimal = new ViewSettings(true, null, null, null, 1, 0.82),
        Cards = new ViewSettings(true, null, null, null, 1, 0.82),
        Full = new ViewSettings(false, null, null, null, 1, 0.82),
        MinimalRows = ["cpu", "gpu", "connector", "ram", "fan", "ssd"],
        CardsItems = ["cpu", "gpu", "connector", "ram", "fan", "disks", "net"],
        MinimalSensors = [],
        CardsSensors = [],
        CardsGraphs = [],
        FullHidden = [],
        Thresholds = new()
        {
            ["cpu"] = new(85, 95),
            ["gpu"] = new(80, 88),
            ["ssd"] = new(65, 75),
            ["hdd"] = new(50, 58),
            ["pin"] = new(8.7f, 9.2f),
        },
        Hotkeys = new()
        {
            ["minimal"] = "Ctrl+Alt+1",
            ["cards"] = "Ctrl+Alt+2",
            ["full"] = "Ctrl+Alt+3",
            ["toggleAll"] = "Ctrl+Alt+H",
            ["arrange"] = "Ctrl+Alt+M",
            ["panels"] = "Ctrl+Alt+P",
            ["pageNext"] = "Ctrl+Alt+PgDn",
            ["pagePrev"] = "Ctrl+Alt+PgUp",
        },
        Periods = PollPeriods.Default,
        SensorNames = [],
    };

    internal AppSettings Clamped() => this with
    {
        Minimal = Minimal.Clamped(),
        Cards = Cards.Clamped(),
        Full = Full.Clamped(),
        Periods = new PollPeriods(AtLeast(Periods.Fast, 0.5), AtLeast(Periods.Board, 0.5), AtLeast(Periods.Storage, 10)),
    };

    private static TimeSpan AtLeast(TimeSpan value, double seconds)
        => value.TotalSeconds < seconds ? TimeSpan.FromSeconds(seconds) : value;
}
