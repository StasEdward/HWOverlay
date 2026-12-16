using HWOverlay.Core.Settings;

namespace HWOverlay.Core.Views;

public record FullLine(string Text, Cell? Value, bool IsHeader);

public record FullPage(IReadOnlyList<IReadOnlyList<FullLine>> Columns, int Page, int PageCount);

/// <summary>Every sensor, in columns. The overlay cannot scroll, so the rest goes to further pages.</summary>
public static class FullView
{
    public static FullPage Build(Snapshot s, AppSettings settings, int rowsPerColumn, int columns, int page)
    {
        rowsPerColumn = Math.Max(2, rowsPerColumn);   // a header and at least one value
        columns = Math.Max(1, columns);

        List<List<FullLine>> all = Layout(s, settings, rowsPerColumn);
        int pageCount = Math.Max(1, (all.Count + columns - 1) / columns);
        page = Math.Clamp(page, 0, pageCount - 1);
        return new FullPage([.. all.Skip(page * columns).Take(columns)], page, pageCount);
    }

    /// <summary>Devices that have something to show, in reading order.</summary>
    public static IEnumerable<DeviceSnapshot> Ordered(Snapshot s) => s.Devices.Where(d => d.Readings.Count > 0).OrderBy(d => Order(d.Device.Kind));

    private static List<List<FullLine>> Layout(Snapshot s, AppSettings settings, int rowsPerColumn)
    {
        var columns = new List<List<FullLine>>();
        List<FullLine>? column = null;
        HashSet<string> hidden = [.. settings.FullHidden];
        foreach (DeviceSnapshot d in Ordered(s).Where(d => !hidden.Contains(d.Device.Id)))
        {
            string title = KeyMetrics.DeviceLabel(d.Device, s);
            bool started = false;
            foreach (SensorReading r in d.Readings.Where(r => !hidden.Contains(r.Id)).OrderBy(r => r.Quantity).ThenBy(r => r.Index))
            {
                int needed = started ? 1 : 2;
                if (column is null || column.Count + needed > rowsPerColumn)
                {
                    columns.Add(column = []);
                    column.Add(new FullLine(started ? $"{title} (продолжение)" : title, null, true));
                }
                else if (!started)
                {
                    column.Add(new FullLine(title, null, true));
                }
                started = true;
                column.Add(new FullLine(settings.SensorNames.GetValueOrDefault(r.Id) ?? r.Name, CommonCells.Sensor(d, r, settings), false));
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
