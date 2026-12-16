using HWOverlay.Core.Settings;

namespace HWOverlay.Core.Views;

public enum Accent { Blue, Teal, Neutral }

public abstract record Card;

/// <param name="Line">Points with X and Y from 0 to 1; Y grows upwards, X = 1 is now.</param>
/// <param name="Extra">Lines below the graph.</param>
public record GraphCard(string Title, Accent Accent, Cell Main, Cell? Load, Cell? Power, IReadOnlyList<(double X, double Y)> Line,
    IReadOnlyList<(string Label, IReadOnlyList<Cell> Values)> Extra) : Card;

public record ListCard(IReadOnlyList<(string Label, IReadOnlyList<Cell> Values)> Rows) : Card;

/// <summary>Builds the cards and keeps the last minute for their graphs.</summary>
public class CardsView
{
    /// <summary>The narrowest graph scale in °C, so that a change of a degree or two does not look like a jump.</summary>
    private const float MinSpan = 20;

    private readonly Dictionary<string, Track> _tracks = [];

    public IReadOnlyList<Card> Build(Snapshot s, AppSettings settings, DateTimeOffset now)
    {
        var cards = new List<Card>();
        var rows = new List<(string, IReadOnlyList<Cell>)>();
        foreach (string item in settings.CardsItems)
        {
            if (Panel.Find(OverlayView.Cards, item) is not { } category)
                continue;

            IReadOnlyList<string> selected = Panel.Selected(OverlayView.Cards, category, settings, s);
            List<(string, IReadOnlyList<Cell>)> sensors = [.. Panel.Sensors(category, selected, s, settings).Select(x => (x.Name, (IReadOnlyList<Cell>)[x.Value]))];
            bool ready = selected.Any(i => !Panel.IsSensor(i));
            switch (category.Key)
            {
                case "cpu":
                    AddProcessor(cards, rows, category, Accent.Blue, DeviceKind.Cpu, KeyMetrics.Cpu(s), selected, sensors, s, settings, now);
                    continue;
                case "gpu":
                    AddProcessor(cards, rows, category, Accent.Teal, DeviceKind.GpuDiscrete, KeyMetrics.Gpu(s, DeviceKind.GpuDiscrete), selected, sensors, s, settings, now);
                    continue;
                case "igpu":
                    AddProcessor(cards, rows, category, Accent.Neutral, DeviceKind.GpuIntegrated, KeyMetrics.Gpu(s, DeviceKind.GpuIntegrated), selected, sensors, s, settings, now);
                    continue;
                case "connector" when ready && Connector.Card(s, settings) is { } connector:
                    cards.Add(connector);
                    break;
                case "ram" when ready:
                    AddRow(rows, category.Title, CommonCells.Memory(s));
                    break;
                case "fan" when ready:
                    AddRow(rows, category.Title, CommonCells.Fans(s, settings, withNames: false));
                    break;
                case "disks" when ready:
                    AddDisks(rows, s, settings);
                    break;
                case "net" when ready:
                    AddRow(rows, category.Title, CommonCells.Network(s, settings));
                    break;
            }
            rows.AddRange(sensors);
        }
        if (rows.Count > 0)
            cards.Add(new ListCard(rows));
        return cards;
    }

    private void AddProcessor(List<Card> cards, List<(string, IReadOnlyList<Cell>)> rows, Category category, Accent accent, DeviceKind kind, Metrics? m,
        IReadOnlyList<string> selected, List<(string, IReadOnlyList<Cell>)> sensors, Snapshot s, AppSettings settings, DateTimeOffset now)
    {
        if (m is null)
            return;

        float? temp = selected.Contains("temp") ? m.Temp : null, load = selected.Contains("load") ? m.Load : null;
        Cell? clock = m.ClockMHz is { } c && selected.Contains("clock") ? new Cell(Format.Value(Quantity.Clock, c)) : null;
        Cell? power = m.PowerW is { } p && selected.Contains("power") ? new Cell(Format.Value(Quantity.Power, p)) : null;
        string name = category.Label;

        if ((temp ?? load) is not { } value)
        {
            // Nothing to draw a graph of: plain rows in the list card.
            if (clock is not null)
                rows.Add(($"{name}, частота", [clock]));
            if (power is not null)
                rows.Add(($"{name}, мощность", [power]));
            rows.AddRange(sensors);
            return;
        }

        bool hasTemp = temp is not null;
        if (!_tracks.TryGetValue(name, out Track? track) || track.IsTemperature != hasTemp)
            _tracks[name] = track = new Track(hasTemp);
        track.History.Add(s.Devices.First(d => d.Device.Kind == kind).ReadAt, value, settings.Periods.Fast);

        if (clock is not null)
            sensors.Insert(0, ("Частота", [clock]));
        Cell? loadCell = load is { } l ? new Cell(Format.Value(Quantity.Load, l)) : null;
        string limit = kind == DeviceKind.Cpu ? "cpu" : "gpu";
        cards.Add(new GraphCard(
            $"{name}, {(hasTemp ? "температура" : "загрузка")} за 60 с",
            accent,
            hasTemp ? Cell.Temperature(value, settings.Thresholds.GetValueOrDefault(limit)) : loadCell!,
            hasTemp ? loadCell : null,
            power,
            Line(track, now),
            sensors));
    }

    private static List<(double, double)> Line(Track track, DateTimeOffset now)
    {
        IReadOnlyList<(double AgeSeconds, float Value)> points = track.History.Points(now);
        if (points.Count == 0)
            return [];

        double low = 0, high = 100;
        if (track.IsTemperature)
        {
            low = points.Min(p => p.Value);
            high = points.Max(p => p.Value);
            if (high - low < MinSpan)
            {
                double middle = (low + high) / 2;
                low = middle - MinSpan / 2;
                high = middle + MinSpan / 2;
            }
        }
        return [.. points.Select(p => (
            Math.Clamp(1 - p.AgeSeconds / TemperatureHistory.WindowSeconds, 0, 1),
            Math.Clamp((p.Value - low) / (high - low), 0, 1)))];
    }

    private static void AddRow(List<(string, IReadOnlyList<Cell>)> rows, string label, IReadOnlyList<Cell> values)
    {
        if (values.Count > 0)
            rows.Add((label, values));
    }

    private static void AddDisks(List<(string, IReadOnlyList<Cell>)> rows, Snapshot s, AppSettings settings)
    {
        var labels = new List<string>();
        var cells = new List<Cell>();
        foreach (IGrouping<bool, DiskMetrics> group in KeyMetrics.Disks(s).Where(d => d.Temp is not null).GroupBy(d => d.IsHdd).OrderBy(g => g.Key))
        {
            DiskMetrics hottest = group.MaxBy(d => d.Temp)!;
            labels.Add(group.Key ? "HDD" : "SSD");
            cells.Add(Cell.Temperature(hottest.Temp!.Value, settings.Thresholds.GetValueOrDefault(group.Key ? "hdd" : "ssd"), hottest.Stale));
        }
        AddRow(rows, string.Join(" / ", labels), cells);
    }

    private sealed record Track(bool IsTemperature)
    {
        public TemperatureHistory History { get; } = new();
    }
}
