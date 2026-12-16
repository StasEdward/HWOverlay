namespace HWOverlay.Core.Tests;

/// <summary>Real sensors of the target PC, recorded by HWOverlay.Probe.</summary>
internal static class Fixture
{
    public static Snapshot Snapshot()
    {
        using var source = new RecordedSource(Path.Combine(AppContext.BaseDirectory, "Fixtures", "probe.json"));
        var normalizer = new SensorNormalizer(new HashSet<string>());
        return new Snapshot(
            [.. source.Devices.Select(d => new DeviceSnapshot(d, normalizer.Normalize(d, source.Read(d.Id), true), default, false))],
            true);
    }
}

internal static class Build
{
    public static readonly DeviceInfo Cpu = new("/intelcpu/0", "CPU", DeviceKind.Cpu);
    public static readonly DeviceInfo Gpu = new("/gpu-nvidia/0", "GPU", DeviceKind.GpuDiscrete);
    public static readonly DeviceInfo Igpu = new("/gpu-intel-integrated/0", "iGPU", DeviceKind.GpuIntegrated);
    public static readonly DeviceInfo Ram = new("/ram", "Total Memory", DeviceKind.Memory);
    public static readonly DeviceInfo Board = new("/motherboard", "Board", DeviceKind.Board);
    public static readonly DeviceInfo Ssd = new("/ssd/2", "SSD", DeviceKind.Storage, DriveNumber: 2);
    public static readonly DeviceInfo Hdd = new("/hdd/0", "HDD", DeviceKind.Storage, IsHdd: true, DriveNumber: 0);
    public static readonly DeviceInfo Nic = new("/nic/1", "Ethernet", DeviceKind.Network);

    public static Snapshot Snap(params DeviceSnapshot[] devices) => new(devices, true);

    public static DeviceSnapshot Dev(DeviceInfo d, params (string Name, Quantity Q, float Value)[] readings)
        => new(d, readings.Select((r, i) => new SensorReading($"{d.Id}/{r.Q}/{i}", r.Name, r.Q, i, r.Value)).ToList(), default, false);
}
