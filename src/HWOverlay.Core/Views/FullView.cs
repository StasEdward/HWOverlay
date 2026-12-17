using HWOverlay.Core.Settings;

namespace HWOverlay.Core.Views;

public record FullLine(string Text, Cell? Value, bool IsHeader);

public record FullPage(IReadOnlyList<IReadOnlyList<FullLine>> Columns, int Page, int PageCount);

/// <summary>Every sensor, in columns. The overlay cannot scroll, so the rest goes to further pages.</summary>
public sealed class FullView
{
    private readonly record struct Slot(string Text, int Device, int Reading);
    private Snapshot? _previous;
    private AppSettings? _settings;
    private int _rows;
    private List<List<Slot>> _columns = [];

    public static FullPage Build(Snapshot s, AppSettings settings, int rowsPerColumn, int columns, int page)
        => new FullView().Update(s, settings, rowsPerColumn, columns, page);

    /// <summary>Keep the order, labels and page breaks. Only format values on the visible page.</summary>
    public FullPage Update(Snapshot s, AppSettings settings, int rowsPerColumn, int columns, int page)
    {
        rowsPerColumn = Math.Max(2, rowsPerColumn);   // a header and at least one value
        columns = Math.Max(1, columns);

        if (_rows != rowsPerColumn || !ReferenceEquals(settings, _settings) || !SameLayout(s))
        {
            _columns = Layout(s, settings, rowsPerColumn);
            _rows = rowsPerColumn;
            _settings = settings;
        }
        _previous = s;
        int pageCount = Math.Max(1, (_columns.Count + columns - 1) / columns);
        page = Math.Clamp(page, 0, pageCount - 1);
        int start = page * columns;
        var visible = new FullLine[Math.Min(columns, _columns.Count - start)][];
        for (int i = 0; i < visible.Length; i++)
        {
            List<Slot> slots = _columns[start + i];
            var lines = visible[i] = new FullLine[slots.Count];
            for (int j = 0; j < slots.Count; j++)
            {
                Slot slot = slots[j];
                DeviceSnapshot device = s.Devices[slot.Device];
                Cell? value = slot.Reading < 0 ? null : CommonCells.Sensor(device, device.Readings[slot.Reading], settings);
                lines[j] = new FullLine(slot.Text, value, value is null);
            }
        }
        return new FullPage(visible, page, pageCount);
    }

    private bool SameLayout(Snapshot current)
    {
        if (_previous is null || current.Devices.Count != _previous.Devices.Count)
            return false;
        for (int i = 0; i < current.Devices.Count; i++)
        {
            DeviceSnapshot a = current.Devices[i], b = _previous.Devices[i];
            if (ReferenceEquals(a, b))
                continue;
            if (a.Device != b.Device || a.Readings.Count != b.Readings.Count)
                return false;
            for (int j = 0; j < a.Readings.Count; j++)
            {
                SensorReading x = a.Readings[j], y = b.Readings[j];
                if (x.Id != y.Id || x.Name != y.Name || x.Quantity != y.Quantity || x.Index != y.Index)
                    return false;
            }
        }
        return true;
    }

    /// <summary>Devices that have something to show, in reading order.</summary>
    public static IEnumerable<DeviceSnapshot> Ordered(Snapshot s) => s.Devices.Where(d => d.Readings.Count > 0).OrderBy(d => Order(d.Device.Kind));

    private static List<List<Slot>> Layout(Snapshot s, AppSettings settings, int rowsPerColumn)
    {
        var columns = new List<List<Slot>>();
        List<Slot>? column = null;
        HashSet<string> hidden = [.. settings.FullHidden];
        foreach (int i in Enumerable.Range(0, s.Devices.Count).OrderBy(i => Order(s.Devices[i].Device.Kind)))
        {
            DeviceSnapshot d = s.Devices[i];
            if (hidden.Contains(d.Device.Id))
                continue;
            string title = KeyMetrics.DeviceLabel(d.Device, s);
            bool started = false;
            foreach (int j in Enumerable.Range(0, d.Readings.Count)
                .OrderBy(j => d.Readings[j].Quantity).ThenBy(j => d.Readings[j].Index))
            {
                SensorReading r = d.Readings[j];
                if (hidden.Contains(r.Id))
                    continue;
                int needed = started ? 1 : 2;
                if (column is null || column.Count + needed > rowsPerColumn)
                {
                    columns.Add(column = []);
                    column.Add(new Slot(started ? $"{title} (continued)" : title, i, -1));
                }
                else if (!started)
                {
                    column.Add(new Slot(title, i, -1));
                }
                started = true;
                column.Add(new Slot(settings.SensorNames.GetValueOrDefault(r.Id) ?? r.Name, i, j));
            }
        }
        return columns;
    }

    private static int Order(DeviceKind kind) => kind switch
    {
        DeviceKind.Cpu => 0,
        DeviceKind.GpuDiscrete => 1,
        DeviceKind.GpuIntegrated => 2,
        DeviceKind.Memory => 3,
        DeviceKind.Board => 4,
        DeviceKind.Storage => 5,
        DeviceKind.Network => 6,
        _ => 7,
    };
}
