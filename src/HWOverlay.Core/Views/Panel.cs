using HWOverlay.Core.Settings;

namespace HWOverlay.Core.Views;

/// <summary>A ready-made value, such as "the highest core clock", that is not a single sensor.</summary>
public record Metric(string Key, string Title, bool OnByDefault = true);

/// <param name="Label">Short name for the minimal view and the titles of cards.</param>
/// <param name="Device">Id of the graphics card a section belongs to.</param>
/// <param name="Legacy">The key that stood for this section before every card had its own: gpu or igpu.</param>
public record Category(string Key, string Title, string Label, IReadOnlyList<Metric> Metrics, string? Device = null, string? Legacy = null);

/// <summary>
/// What the minimal and cards panels show. Every category has ready-made values and any sensor of its devices;
/// a choice is a list of metric keys and sensor ids. Every graphics card is a category of its own, keyed by its id.
/// </summary>
public static class Panel
{
    /// <summary>Old keys: every graphics card, and every graphics built into the processor, that is not listed by its id.</summary>
    public const string AllCards = "gpu", AllBuiltIn = "igpu";

    private static readonly Metric
        Temperature = new("temp", "Temperature"), Load = new("load", "Load"), Clock = new("clock", "Clock"), Power = new("power", "Power");

    /// <summary>Where the graphics cards go in the list.</summary>
    private static readonly Category Cards = new("", "", "", []);

    private static readonly Category
        Pins = new("connector", "12V-2x6 connector", "12V", [new("pins", "Current per pin")]),
        Board = new("board", "Motherboard", "MB", []),
        Fans = new("fan", "Fans", "FAN", [new("all", "All fans")]),
        Ram = new("ram", "Memory", "RAM", [new("used", "Used / total")]),
        Net = new("net", "Network", "NET", [new("speed", "Download and upload speed")]);

    private static readonly Category[] MinimalCategories =
    [
        new("cpu", "Processor", "CPU", [Temperature, Load, Clock, Power]), Cards, Pins, Board, Fans, Ram,
        new("ssd", "SSD", "SSD", [new("temp", "Temperature of every SSD")]),
        new("hdd", "HDD", "HDD", [new("temp", "Temperature of every HDD")]),
        Net,
    ];

    private static readonly Category[] CardsCategories =
    [
        // The clock does not fit next to the graph, so it is an extra line the user can turn on.
        new("cpu", "Processor", "CPU", [Temperature, Load, Clock with { OnByDefault = false }, Power]), Cards,
        Pins, Board, Fans, Ram,
        new("disks", "Disks", "SSD / HDD", [new("temp", "Highest temperature")]),
        Net,
    ];

    public static IReadOnlyList<Category> Categories(OverlayView view, Snapshot s)
        => [.. (view == OverlayView.Cards ? CardsCategories : MinimalCategories).SelectMany(c => c == Cards ? GraphicsCards(view, s) : [c])];

    /// <summary>Expand the graphics cards once for all rows in a frame.</summary>
    public static IEnumerable<Category> VisibleCategories(OverlayView view, AppSettings settings, Snapshot snapshot)
    {
        var categories = Categories(view, snapshot);
        foreach (string row in Rows(view, settings, snapshot))
        {
            foreach (Category category in categories)
            {
                if (!category.Key.Equals(row, StringComparison.OrdinalIgnoreCase))
                    continue;
                yield return category;
                break;
            }
        }
    }

    public static GpuMetrics RequestedGpu(DeviceInfo gpu, AppSettings settings, bool minimal, bool cards)
    {
        var snapshot = new Snapshot([new DeviceSnapshot(gpu, [], default, false)], false);
        GpuMetrics result = GpuMetrics.None;
        if (minimal)
            Include(OverlayView.Minimal);
        if (cards)
            Include(OverlayView.Cards);
        return result;

        void Include(OverlayView view)
        {
            foreach (Category category in VisibleCategories(view, settings, snapshot))
            {
                if (category.Key == "connector")
                    result |= GpuMetrics.Connector;
                if (category.Device != gpu.Id)
                    continue;
                foreach (string item in Selected(view, category, settings, snapshot))
                    result |= MetricOf(item);
                if (view == OverlayView.Cards && Graph(category, settings) is { } graph)
                    result |= MetricOf(graph);
            }
        }

        static GpuMetrics MetricOf(string key) => key switch
        {
            "temp" => GpuMetrics.Temperature,
            "load" => GpuMetrics.Load,
            "clock" => GpuMetrics.Clock,
            "power" => GpuMetrics.Power,
            _ => GpuMetrics.AllSensors,
        };
    }

    public static Category? Find(OverlayView view, string key, Snapshot s)
        => Categories(view, s).FirstOrDefault(c => c.Key.Equals(key, StringComparison.OrdinalIgnoreCase));

    /// <summary>Sections as the settings file lists them, old keys included. Enough to know which devices to read.</summary>
    public static string[] Rows(OverlayView view, AppSettings s) => view == OverlayView.Cards ? s.CardsItems : s.MinimalRows;

    /// <summary>Sections in their order, with the old keys replaced by the cards they stand for.</summary>
    public static string[] Rows(OverlayView view, AppSettings settings, Snapshot s)
    {
        string[] rows = Rows(view, settings);
        List<Category> cards = [.. GraphicsCards(view, s)];
        bool Listed(Category c) => rows.Contains(c.Key, StringComparer.OrdinalIgnoreCase);
        var result = new List<string>();
        foreach (string row in rows)
        {
            if (row.Equals(AllCards, StringComparison.OrdinalIgnoreCase) || row.Equals(AllBuiltIn, StringComparison.OrdinalIgnoreCase))
                result.AddRange(cards.Where(c => row.Equals(c.Legacy, StringComparison.OrdinalIgnoreCase) && !Listed(c)).Select(c => c.Key));
            else
                result.Add(row);
        }
        return [.. result.Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    public static Dictionary<string, string[]> Choices(OverlayView view, AppSettings s) => view == OverlayView.Cards ? s.CardsSensors : s.MinimalSensors;

    /// <summary>The chosen metric keys and sensor ids of a category.</summary>
    public static IReadOnlyList<string> Selected(OverlayView view, Category category, AppSettings settings, Snapshot s)
        => Own(Choices(view, settings), category) is { Length: > 0 } chosen ? chosen : Default(category, s);

    /// <summary>The value of a category in a map by section: its own, or that of the old key it falls under.</summary>
    public static T? Own<T>(IReadOnlyDictionary<string, T> map, Category category) where T : class
        => map.GetValueOrDefault(category.Key) ?? (category.Legacy is { } legacy ? map.GetValueOrDefault(legacy) : null);

    public static IReadOnlyList<string> Default(Category category, Snapshot s)
        => category.Key == "board"
            ? [.. Owned(category.Key, s).Where(x => x.Reading.Quantity == Quantity.Temperature).Select(x => x.Reading.Id)]
            : [.. category.Metrics.Where(m => m.OnByDefault).Select(m => m.Key)];

    /// <summary>A section for every graphics card: first the cards, then the graphics built into the processor.</summary>
    private static IEnumerable<Category> GraphicsCards(OverlayView view, Snapshot s)
    {
        Metric[] metrics = view == OverlayView.Cards ? [Temperature, Load, Clock with { OnByDefault = false }, Power] : [Temperature, Load, Clock, Power];
        List<DeviceInfo> gpus = [.. s.Devices.Select(d => d.Device).Where(d => d.Kind == DeviceKind.GpuDiscrete)
            .Concat(s.Devices.Select(d => d.Device).Where(d => d.Kind == DeviceKind.GpuIntegrated))];
        var seen = new Dictionary<string, int>();
        foreach (DeviceInfo gpu in gpus)
        {
            int n = seen[gpu.Name] = seen.GetValueOrDefault(gpu.Name) + 1;
            string twin = n > 1 ? $" #{n}" : "";
            yield return new Category(gpu.Id, gpu.Name + twin, KeyMetrics.ShortName(gpu) + twin, metrics, gpu.Id,
                gpu.Kind == DeviceKind.GpuDiscrete ? AllCards : AllBuiltIn);
        }
    }
    /// <summary>All sensors that can be chosen in a category.</summary>
    public static IEnumerable<(DeviceSnapshot Device, SensorReading Reading)> Owned(string category, Snapshot s)
        => s.Devices.SelectMany(d => d.Readings.Where(r => Owns(category, d.Device, r)).Select(r => (d, r)));

    /// <summary>Chosen single sensors as name and value, in the order of the choice.</summary>
    public static IReadOnlyList<(string Name, Cell Value)> Sensors(Category category, IReadOnlyList<string> selected, Snapshot s, AppSettings settings)
    {
        if (!selected.Any(IsSensor))
            return [];
        Dictionary<string, (DeviceSnapshot Device, SensorReading Reading)> owned = Owned(category.Key, s).ToDictionary(x => x.Reading.Id);
        return [.. selected.Where(owned.ContainsKey).Select(id => owned[id])
            .Select(x => (NameOf(x.Device, x.Reading, s, settings), CommonCells.Sensor(x.Device, x.Reading, settings)))];
    }

    public static bool IsSensor(string item) => item.StartsWith('/');

    /// <summary>Whether the item can be the graph of a card: any sensor, and the four values of the processor and graphics cards.</summary>
    public static bool CanGraph(Category category, string item)
        => IsSensor(item) || ((category.Key == "cpu" || category.Device is not null) && item is "temp" or "load" or "clock" or "power");

    /// <summary>The marked graph of a category in the cards view, if it can be one.</summary>
    public static string? Graph(Category category, AppSettings settings)
        => Own(settings.CardsGraphs, category) is { } item && CanGraph(category, item) ? item : null;

    /// <summary>A sensor of the category by id, with its name as the panels show it.</summary>
    public static (DeviceSnapshot Device, SensorReading Reading, string Name)? Sensor(Category category, string id, Snapshot s, AppSettings settings)
        => Owned(category.Key, s).FirstOrDefault(x => x.Reading.Id == id) is ({ } d, { } r) ? (d, r, NameOf(d, r, s, settings)) : null;

    private static string NameOf(DeviceSnapshot d, SensorReading r, Snapshot s, AppSettings settings)
    {
        if (settings.SensorNames.TryGetValue(r.Id, out string? custom))
            return custom;
        bool oneOfMany = d.Device.Kind is DeviceKind.Storage or DeviceKind.Network || (d.Device.Kind == DeviceKind.Memory && d.Device.Id != KeyMetrics.PhysicalMemoryId);
        return oneOfMany ? $"{r.Name}, {KeyMetrics.DeviceLabel(d.Device, s)}" : r.Name;
    }

    private static bool Owns(string category, DeviceInfo d, SensorReading r) => d.Kind switch
    {
        DeviceKind.Cpu => category == "cpu",
        DeviceKind.GpuDiscrete or DeviceKind.GpuIntegrated => category == d.Id,
        DeviceKind.Memory => category == "ram",
        DeviceKind.Board => category == (r.Quantity == Quantity.Fan ? "fan" : "board"),
        DeviceKind.Storage => category == "disks" || category == (d.IsHdd ? "hdd" : "ssd"),
        DeviceKind.Network => category == "net",
        _ => false,
    };
}
