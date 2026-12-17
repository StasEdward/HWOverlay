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

    /// <summary>The narrowest scale of other values, as a share of the value, and never under 1.</summary>
    private const double MinShare = 0.1;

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
            string? mark = Panel.Graph(category, settings);
            List<(string, IReadOnlyList<Cell>)> sensors = [.. Panel.Sensors(category, [.. selected.Where(i => i != mark)], s, settings)
                .Select(x => (x.Name, (IReadOnlyList<Cell>)[x.Value]))];
            bool ready = selected.Any(i => !Panel.IsSensor(i));
            switch (category.Key)
            {
                case "cpu":
                    AddProcessor(cards, rows, category, Accent.Blue, DeviceKind.Cpu, KeyMetrics.Cpu(s), selected, mark, sensors, s, settings, now);
                    continue;
                case "gpu":
                    AddProcessor(cards, rows, category, Accent.Teal, DeviceKind.GpuDiscrete, KeyMetrics.Gpu(s, DeviceKind.GpuDiscrete), selected, mark, sensors, s, settings, now);
                    continue;
                case "igpu":
                    AddProcessor(cards, rows, category, Accent.Neutral, DeviceKind.GpuIntegrated, KeyMetrics.Gpu(s, DeviceKind.GpuIntegrated), selected, mark, sensors, s, settings, now);
                    continue;
            }

            if (mark is not null && Panel.Sensor(category, mark, s, settings) is { } marked)
            {
                Graphed graph = FromSensor(marked, settings);
                cards.Add(new GraphCard($"{graph.Title}, last 60 s", Accent.Neutral, graph.Cell, null, null, Draw(category.Key, graph, settings, now), []));
            }
            switch (category.Key)
            {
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

    /// <summary>Lowest and highest value of the graph's scale.</summary>
    public static (double Low, double High) Range(Quantity quantity, IReadOnlyCollection<float> values)
    {
        if (quantity is Quantity.Load or Quantity.Level)
            return (0, 100);

        double low = values.Min(), high = values.Max();
        double span = quantity == Quantity.Temperature ? MinSpan : Math.Max(Math.Abs(low + high) / 2 * MinShare, 1);
        if (high - low < span)
        {
            double middle = (low + high) / 2;
            (low, high) = (middle - span / 2, middle + span / 2);
        }
        return (low, high);
    }

    private void AddProcessor(List<Card> cards, List<(string, IReadOnlyList<Cell>)> rows, Category category, Accent accent, DeviceKind kind, Metrics? m,
        IReadOnlyList<string> selected, string? mark, List<(string, IReadOnlyList<Cell>)> sensors, Snapshot s, AppSettings settings, DateTimeOffset now)
    {
        if (m is null)
            return;

        string name = category.Label;
        DeviceSnapshot device = s.Devices.First(d => d.Device.Kind == kind);
        Threshold? limit = settings.Thresholds.GetValueOrDefault(kind == DeviceKind.Cpu ? "cpu" : "gpu");
        Graphed? Value(string key) => FromMetric(key, m, name, device, limit);
        bool On(string key) => selected.Contains(key);

        // The marked item; otherwise the temperature, or the load.
        Graphed? graph = mark is null ? null
            : Panel.IsSensor(mark) ? Panel.Sensor(category, mark, s, settings) is { } marked ? FromSensor(marked, settings) : null
            : Value(mark);
        graph ??= (On("temp") ? Value("temp") : null) ?? (On("load") ? Value("load") : null);

        Graphed? Shown(string key) => On(key) && graph?.Item != key ? Value(key) : null;
        if (graph is null)
        {
            // Nothing to draw a graph of: plain rows in the list card.
            if (Shown("clock") is { } clock)
                rows.Add(($"{name} clock", [clock.Cell]));
            if (Shown("power") is { } power)
                rows.Add(($"{name} power", [power.Cell]));
            rows.AddRange(sensors);
            return;
        }

        // Values that are not the graph: load and power on the right, the temperature and the clock as lines below.
        if (Shown("clock") is { } clockLine)
            sensors.Insert(0, ("Clock", [clockLine.Cell]));
        if (Shown("temp") is { } tempLine)
            sensors.Insert(0, ("Temperature", [tempLine.Cell]));
        cards.Add(new GraphCard(
            $"{graph.Title}, last 60 s",
            accent,
            graph.Cell,
            Shown("load")?.Cell,
            Shown("power")?.Cell,
            Draw(category.Key, graph, settings, now),
            sensors));
    }

    private static Graphed? FromMetric(string key, Metrics m, string name, DeviceSnapshot device, Threshold? limit)
    {
        (float? value, Quantity quantity, string title) = key switch
        {
            "temp" => (m.Temp, Quantity.Temperature, "temperature"),
            "load" => (m.Load, Quantity.Load, "load"),
            "clock" => (m.ClockMHz, Quantity.Clock, "clock"),
            "power" => (m.PowerW, Quantity.Power, "power"),
            _ => (null, Quantity.Other, ""),
        };
        if (value is not { } v)
            return null;
        Cell cell = quantity == Quantity.Temperature ? Cell.Temperature(v, limit) : new Cell(Format.Value(quantity, v));
        return new Graphed(key, $"{name} {title}", quantity, v, cell, device);
    }

    private static Graphed FromSensor((DeviceSnapshot Device, SensorReading Reading, string Name) x, AppSettings settings)
        => new(x.Reading.Id, x.Name, x.Reading.Quantity, x.Reading.Value, CommonCells.Sensor(x.Device, x.Reading, settings), x.Device);

    /// <summary>Adds the value to the category's last minute and returns its line. Another item starts a new line.</summary>
    private List<(double, double)> Draw(string category, Graphed graph, AppSettings settings, DateTimeOffset now)
    {
        if (!_tracks.TryGetValue(category, out Track? track) || track.Item != graph.Item || track.Quantity != graph.Quantity)
            _tracks[category] = track = new Track(graph.Item, graph.Quantity);
        TimeSpan period = graph.Device.Device.Kind switch
        {
            DeviceKind.Board => settings.Periods.Board,
            DeviceKind.Storage => settings.Periods.Storage,
            _ => settings.Periods.Fast,
        };
        track.History.Add(graph.Device.ReadAt, graph.Value, period);

        IReadOnlyList<(double AgeSeconds, float Value)> points = track.History.Points(now);
        if (points.Count == 0)
            return [];
        (double low, double high) = Range(track.Quantity, [.. points.Select(p => p.Value)]);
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

    /// <param name="Item">Ready-made value key or sensor id.</param>
    private sealed record Graphed(string Item, string Title, Quantity Quantity, float Value, Cell Cell, DeviceSnapshot Device);

    private sealed record Track(string Item, Quantity Quantity)
    {
        public TemperatureHistory History { get; } = new();
    }
}
