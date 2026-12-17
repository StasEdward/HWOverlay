using System.Globalization;
using HWOverlay.Core.Settings;

namespace HWOverlay.Core.Views;

/// <param name="IsSensor">A single sensor: its value and then its name.</param>
/// <param name="IsProcessor">Temperature, load, clock and power of the processor or a graphics card, which keep their columns.</param>
public record MinimalRow(string Label, IReadOnlyList<Cell> Cells, bool IsSensor = false, bool IsProcessor = false);

public static class MinimalView
{
    public static IReadOnlyList<MinimalRow> Build(Snapshot s, AppSettings settings)
    {
        var rows = new List<MinimalRow>();
        foreach (string item in Panel.Rows(OverlayView.Minimal, settings, s))
        {
            if (Panel.Find(OverlayView.Minimal, item, s) is not { } category)
                continue;

            string label = category.Label;
            IReadOnlyList<string> selected = Panel.Selected(OverlayView.Minimal, category, settings, s);
            IReadOnlyList<Cell> cells = Ready(category, selected, s, settings);
            if (cells.Count > 0)
            {
                rows.Add(new MinimalRow(label, cells, IsProcessor: category.Key == "cpu" || category.Device is not null));
                label = "";   // further lines belong to the same category
            }
            foreach ((string name, Cell value) in Panel.Sensors(category, selected, s, settings))
            {
                rows.Add(new MinimalRow(label, [value, new Cell(name, Severity.Muted)], true));
                label = "";
            }
        }
        return rows;
    }

    /// <summary>Leaves only as many rows as fit the screen and says how many are missing.</summary>
    public static IReadOnlyList<MinimalRow> Cap(IReadOnlyList<MinimalRow> rows, int max)
    {
        max = Math.Max(2, max);
        return rows.Count <= max ? rows : [.. rows.Take(max - 1), new MinimalRow("", [new Cell($"… {rows.Count - max + 1} more", Severity.Muted)])];
    }

    private static IReadOnlyList<Cell> Ready(Category category, IReadOnlyList<string> selected, Snapshot s, AppSettings settings)
    {
        if (!selected.Any(i => !Panel.IsSensor(i)))
            return [];
        if (category.Device is { } gpu)
            return Processor(KeyMetrics.Gpu(s, gpu), selected, settings.Thresholds.GetValueOrDefault("gpu"));
        return category.Key switch
        {
            "cpu" => Processor(KeyMetrics.Cpu(s), selected, settings.Thresholds.GetValueOrDefault("cpu")),
            "connector" => Connector.Cells(s, settings),
            "ram" => CommonCells.Memory(s),
            "fan" => CommonCells.Fans(s, settings, withNames: true),
            "ssd" => Disks(s, settings, hdd: false),
            "hdd" => Disks(s, settings, hdd: true),
            "net" => CommonCells.Network(s, settings),
            _ => [],
        };
    }

    private static IReadOnlyList<Cell> Processor(Metrics? m, IReadOnlyList<string> selected, Threshold? limit)
    {
        var cells = new List<Cell>();
        if (m?.Temp is { } temp && selected.Contains("temp"))
            cells.Add(Cell.Temperature(temp, limit));
        if (m?.Load is { } load && selected.Contains("load"))
            cells.Add(new Cell(Format.Value(Quantity.Load, load)));
        if (m?.ClockMHz is { } clock && selected.Contains("clock"))
            cells.Add(new Cell(Format.Value(Quantity.Clock, clock)));
        if (m?.PowerW is { } power && selected.Contains("power"))
            cells.Add(new Cell(Format.Value(Quantity.Power, power)));
        return cells;
    }

    private static List<Cell> Disks(Snapshot s, AppSettings settings, bool hdd)
        => [.. KeyMetrics.Disks(s)
            .Where(d => d.IsHdd == hdd && d.Temp is not null)
            .Select(d => Cell.Temperature(d.Temp!.Value, settings.Thresholds.GetValueOrDefault(hdd ? "hdd" : "ssd"), d.Stale))];
}

/// <summary>Cells that look the same in several views.</summary>
internal static class CommonCells
{
    public static IReadOnlyList<Cell> Memory(Snapshot s)
        => KeyMetrics.Memory(s) is { } m ? [new Cell(Format.Memory(m.Used, m.Total))] : [];

    public static IReadOnlyList<Cell> Network(Snapshot s, AppSettings settings)
        => KeyMetrics.Network(s, settings.NetworkAdapter) is { } n
            ? [new Cell($"↓ {Format.Value(Quantity.Throughput, n.Down)}"), new Cell($"↑ {Format.Value(Quantity.Throughput, n.Up)}")]
            : [];

    public static IReadOnlyList<Cell> Fans(Snapshot s, AppSettings settings, bool withNames)
        => [.. KeyMetrics.Fans(s).Select(f => new Cell(
            (withNames ? FanName(f, settings) + " " : "") + f.Value.ToString("0", CultureInfo.InvariantCulture),
            f.Value <= 0 ? Severity.Critical : Severity.Normal))];

    /// <summary>Value of a single sensor, coloured by its limits.</summary>
    public static Cell Sensor(DeviceSnapshot d, SensorReading r, AppSettings settings)
    {
        if (r.Quantity == Quantity.Temperature)
            return Cell.Temperature(r.Value, LimitKey(d.Device) is { } key ? settings.Thresholds.GetValueOrDefault(key) : null, d.Stale);

        string text = Format.Value(r.Quantity, r.Value) + (r.Uncertain ? " ?" : "");
        if (d.Device.Kind == DeviceKind.Board && r is { Quantity: Quantity.Fan, Value: <= 0 })
            return new Cell(text, Severity.Critical);
        if (Connector.IsPin(r))
            return new Cell(text, Connector.OverloadOf(r.Value, settings));
        return new Cell(text, d.Stale ? Severity.Muted : Severity.Normal);
    }

    private static string? LimitKey(DeviceInfo d) => d.Kind switch
    {
        DeviceKind.Cpu => "cpu",
        DeviceKind.GpuDiscrete or DeviceKind.GpuIntegrated => "gpu",
        DeviceKind.Storage => d.IsHdd ? "hdd" : "ssd",
        _ => null,
    };

    private static string FanName(SensorReading fan, AppSettings settings)
        => settings.SensorNames.TryGetValue(fan.Id, out string? custom)
            ? custom
            : fan.Name.Replace("System Fan #", "SYS", StringComparison.Ordinal).Replace(" Fan", "", StringComparison.Ordinal);
}
