using HWOverlay.Core.Settings;

namespace HWOverlay.Core.Views;

/// <summary>A ready-made value, such as "the highest core clock", that is not a single sensor.</summary>
public record Metric(string Key, string Title, bool OnByDefault = true);

/// <param name="Label">Short name for the minimal view.</param>
public record Category(string Key, string Title, string Label, IReadOnlyList<Metric> Metrics);

/// <summary>
/// What the minimal and cards panels show. Every category has ready-made values and any sensor of its devices;
/// a choice is a list of metric keys and sensor ids.
/// </summary>
public static class Panel
{
    private static readonly Metric
        Temperature = new("temp", "Temperature"), Load = new("load", "Load"), Clock = new("clock", "Clock"), Power = new("power", "Power");

    private static readonly Category
        Gpu = new("gpu", "Graphics card", "GPU", [Temperature, Load, Clock, Power]),
        Igpu = new("igpu", "Integrated graphics", "iGPU", [Temperature, Load, Clock, Power]),
        Pins = new("connector", "12V-2x6 connector", "12V", [new("pins", "Current per pin")]),
        Board = new("board", "Motherboard", "MB", []),
        Fans = new("fan", "Fans", "FAN", [new("all", "All fans")]),
        Ram = new("ram", "Memory", "RAM", [new("used", "Used / total")]),
        Net = new("net", "Network", "NET", [new("speed", "Download and upload speed")]);

    private static readonly Category[] MinimalCategories =
    [
        new("cpu", "Processor", "CPU", [Temperature, Load, Clock, Power]), Gpu, Igpu, Pins, Board, Fans, Ram,
        new("ssd", "SSD", "SSD", [new("temp", "Temperature of every SSD")]),
        new("hdd", "HDD", "HDD", [new("temp", "Temperature of every HDD")]),
        Net,
    ];

    private static readonly Category[] CardsCategories =
    [
        // The clock does not fit next to the graph, so it is an extra line the user can turn on.
        new("cpu", "Processor", "CPU", [Temperature, Load, Clock with { OnByDefault = false }, Power]),
        Gpu with { Metrics = [Temperature, Load, Clock with { OnByDefault = false }, Power] },
        Igpu with { Metrics = [Temperature, Load, Clock with { OnByDefault = false }, Power] },
        Pins, Board, Fans, Ram,
        new("disks", "Disks", "SSD / HDD", [new("temp", "Highest temperature")]),
        Net,
    ];

    public static IReadOnlyList<Category> Categories(OverlayView view) => view == OverlayView.Cards ? CardsCategories : MinimalCategories;

    public static Category? Find(OverlayView view, string key)
        => Categories(view).FirstOrDefault(c => c.Key.Equals(key, StringComparison.OrdinalIgnoreCase));

    public static string[] Rows(OverlayView view, AppSettings s) => view == OverlayView.Cards ? s.CardsItems : s.MinimalRows;

    public static Dictionary<string, string[]> Choices(OverlayView view, AppSettings s) => view == OverlayView.Cards ? s.CardsSensors : s.MinimalSensors;

    /// <summary>The chosen metric keys and sensor ids of a category.</summary>
    public static IReadOnlyList<string> Selected(OverlayView view, Category category, AppSettings settings, Snapshot s)
        => Choices(view, settings).GetValueOrDefault(category.Key) is { Length: > 0 } chosen ? chosen : Default(category, s);

    public static IReadOnlyList<string> Default(Category category, Snapshot s)
        => category.Key == "board"
            ? [.. Owned(category.Key, s).Where(x => x.Reading.Quantity == Quantity.Temperature).Select(x => x.Reading.Id)]
            : [.. category.Metrics.Where(m => m.OnByDefault).Select(m => m.Key)];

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
        => IsSensor(item) || (category.Key is "cpu" or "gpu" or "igpu" && item is "temp" or "load" or "clock" or "power");

    /// <summary>The marked graph of a category in the cards view, if it can be one.</summary>
    public static string? Graph(Category category, AppSettings settings)
        => settings.CardsGraphs.GetValueOrDefault(category.Key) is { } item && CanGraph(category, item) ? item : null;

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
        DeviceKind.GpuDiscrete => category == "gpu",
        DeviceKind.GpuIntegrated => category == "igpu",
        DeviceKind.Memory => category == "ram",
        DeviceKind.Board => category == (r.Quantity == Quantity.Fan ? "fan" : "board"),
        DeviceKind.Storage => category == "disks" || category == (d.IsHdd ? "hdd" : "ssd"),
        DeviceKind.Network => category == "net",
        _ => false,
    };
}
