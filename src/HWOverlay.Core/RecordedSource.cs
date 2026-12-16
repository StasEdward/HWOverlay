using System.Text.Json;

namespace HWOverlay.Core;

/// <summary>Plays back sensors saved by HWOverlay.Probe: for tests and for --demo, which needs no driver or administrator rights.</summary>
public sealed class RecordedSource : ISensorSource
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly Dictionary<string, List<SensorReading>> _readings = [];
    private readonly bool _animate;
    private int _reads;

    /// <param name="animate">Makes temperatures, load and power move, so that graphs have something to show.</param>
    public RecordedSource(string path, bool animate = false)
    {
        _animate = animate;
        Row[] rows = JsonSerializer.Deserialize<Row[]>(File.ReadAllText(path), Json)!;
        var devices = new List<DeviceInfo>();
        foreach (IGrouping<string, Row> group in rows.GroupBy(r => r.ParentId ?? r.DeviceId))
        {
            Row first = group.First();
            string type = first.ParentId is null ? first.HardwareType : "Motherboard";
            if (RawMapping.Device(group.Key, first.ParentName ?? first.DeviceName, type) is not { } device)
                continue;
            devices.Add(device);
            _readings[device.Id] = [.. group
                .Select(r => RawMapping.Reading(r.SensorId, r.SensorName, r.SensorType, r.Index, r.Value, device.Kind))
                .OfType<SensorReading>()];
        }
        Devices = devices;
    }

    public IReadOnlyList<DeviceInfo> Devices { get; }

    public bool DriverAvailable => true;

    public IReadOnlyList<SensorReading> Read(string deviceId)
    {
        List<SensorReading> readings = _readings[deviceId];
        if (!_animate)
            return readings;
        double wave = 1 + 0.12 * Math.Sin(_reads++ / 9.0) + 0.05 * Math.Sin(_reads / 2.3);
        return [.. readings.Select(r => r.Quantity is Quantity.Temperature or Quantity.Load or Quantity.Power ? r with { Value = (float)(r.Value * wave) } : r)];
    }

    public void Dispose() { }

    private sealed record Row(string DeviceId, string DeviceName, string HardwareType, string? ParentId, string? ParentName,
        string SensorId, string SensorName, string SensorType, int Index, float? Value);
}
