namespace HWOverlay.Core.Views;

public record Metrics(float? Temp, float? Load, float? ClockMHz, float? PowerW);

public record DiskMetrics(string Label, bool IsHdd, float? Temp, bool Stale);

/// <summary>Finds the few values the minimal and cards views show among all sensors.</summary>
public static class KeyMetrics
{
    internal const string PhysicalMemoryId = "/ram";

    public static Metrics? Cpu(Snapshot s)
    {
        if (Find(s, d => d.Kind == DeviceKind.Cpu) is not { } cpu)
            return null;
        List<float> clocks = [.. cpu.Readings.Where(r => r.Quantity == Quantity.Clock && r.Name != "Bus Speed").Select(r => r.Value)];
        // Intel calls the whole chip "CPU Package"; Ryzen calls its temperature Tctl/Tdie and its power "Package".
        return new Metrics(
            Value(cpu, Quantity.Temperature, "CPU Package") ?? Value(cpu, Quantity.Temperature, "Core (Tctl/Tdie)")
                ?? Value(cpu, Quantity.Temperature, "Core (Tctl)") ?? Value(cpu, Quantity.Temperature, "Core (Tdie)"),
            Value(cpu, Quantity.Load, "CPU Total"),
            clocks.Count > 0 ? clocks.Max() : null,
            Value(cpu, Quantity.Power, "CPU Package") ?? Value(cpu, Quantity.Power, "Package"));
    }

    public static Metrics? Gpu(Snapshot s, string deviceId)
    {
        if (Find(s, d => d.Id == deviceId) is not { } gpu)
            return null;
        return new Metrics(
            Value(gpu, Quantity.Temperature, "GPU Core"),
            Value(gpu, Quantity.Load, "GPU Core") ?? Value(gpu, Quantity.Load, "D3D 3D"),
            Value(gpu, Quantity.Clock, "GPU Core"),
            Value(gpu, Quantity.Power, "GPU Package") ?? Value(gpu, Quantity.Power, "GPU Power"));
    }

    public static (float Used, float Total)? Memory(Snapshot s)
        => Find(s, d => d.Id == PhysicalMemoryId) is { } ram
           && Value(ram, Quantity.Data, "Memory Used") is { } used
           && Value(ram, Quantity.Data, "Memory Available") is { } available
            ? (used, used + available)
            : null;

    public static IReadOnlyList<SensorReading> Fans(Snapshot s)
        => Find(s, d => d.Kind == DeviceKind.Board)?.Readings.Where(r => r.Quantity == Quantity.Fan).OrderBy(r => r.Index).ToList() ?? [];

    public static IReadOnlyList<DiskMetrics> Disks(Snapshot s)
    {
        List<DeviceSnapshot> disks = [.. s.Devices.Where(d => d.Device.Kind == DeviceKind.Storage).OrderBy(d => d.Device.DriveNumber)];
        return [.. disks.Select(d => new DiskMetrics(
            DeviceLabel(d.Device, s),
            d.Device.IsHdd,
            Value(d, Quantity.Temperature, "Composite Temperature") ?? Value(d, Quantity.Temperature, "Temperature"),
            d.Stale))];
    }

    /// <summary>
    /// The model of a graphics card, without the maker and "Graphics": "RTX 5080", "RX 9070 XT", "UHD 770".
    /// Built-in graphics without a model number are "Radeon iGPU".
    /// </summary>
    public static string ShortName(DeviceInfo gpu)
    {
        List<string> words = [.. gpu.Name.Replace("(TM)", " ").Replace("(R)", " ").Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(w => w is not ("NVIDIA" or "AMD" or "Intel" or "GeForce" or "Graphics"))];
        if (words is ["Radeon", "RX", ..])
            words.RemoveAt(0);
        bool builtIn = gpu.Kind == DeviceKind.GpuIntegrated;
        if (builtIn && !words.Any(w => w.Any(char.IsDigit)))
            words.Add("iGPU");
        return words.Count > 0 ? string.Join(' ', words) : builtIn ? "iGPU" : "GPU";
    }

    /// <summary>Device name, with the drive number when several devices share the name.</summary>
    public static string DeviceLabel(DeviceInfo device, Snapshot s)
        => device.DriveNumber is { } n && s.Devices.Count(d => d.Device.Name == device.Name) > 1 ? $"{device.Name} ({n})" : device.Name;

    public static (float Down, float Up)? Network(Snapshot s, string? adapter)
    {
        IEnumerable<DeviceSnapshot> nics = s.Devices.Where(d => d.Device.Kind == DeviceKind.Network);
        DeviceSnapshot? nic = adapter is null
            ? nics.MaxBy(d => Value(d, Quantity.Data, "Data Downloaded") ?? 0)
            : nics.FirstOrDefault(d => d.Device.Name == adapter);
        return nic is not null
               && Value(nic, Quantity.Throughput, "Download Speed") is { } down
               && Value(nic, Quantity.Throughput, "Upload Speed") is { } up
            ? (down, up)
            : null;
    }

    /// <summary>Devices that must be polled to fill the given rows.</summary>
    /// <param name="sensors">Chosen single sensors: they can belong to a device the ready-made values do not need.</param>
    public static IReadOnlySet<string> RequiredDevices(IReadOnlyList<DeviceInfo> all, IEnumerable<string> items, IReadOnlyList<string>? sensors = null)
    {
        HashSet<string> wanted = [.. items.Select(i => i.ToLowerInvariant())];
        return all.Where(d => d.Kind switch
        {
            DeviceKind.Cpu => wanted.Contains("cpu"),
            DeviceKind.GpuDiscrete => wanted.Contains(d.Id.ToLowerInvariant()) || wanted.Contains(Panel.AllCards) || wanted.Contains("connector"),
            DeviceKind.GpuIntegrated => wanted.Contains(d.Id.ToLowerInvariant()) || wanted.Contains(Panel.AllBuiltIn),
            DeviceKind.Memory => wanted.Contains("ram") && (d.Id == PhysicalMemoryId || sensors?.Any(id => id.StartsWith(d.Id + "/", StringComparison.Ordinal)) == true),
            DeviceKind.Board => wanted.Contains("fan") || wanted.Contains("board"),
            DeviceKind.Storage => wanted.Contains("disks") || wanted.Contains(d.IsHdd ? "hdd" : "ssd"),
            DeviceKind.Network => wanted.Contains("net"),
            _ => false,
        }).Select(d => d.Id).ToHashSet();
    }

    private static DeviceSnapshot? Find(Snapshot s, Func<DeviceInfo, bool> match) => s.Devices.FirstOrDefault(d => match(d.Device));

    private static float? Value(DeviceSnapshot d, Quantity quantity, string name)
        => d.Readings.FirstOrDefault(r => r.Quantity == quantity && r.Name == name)?.Value;
}
