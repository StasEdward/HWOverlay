using HWOverlay.Core.Views;
using static HWOverlay.Core.Tests.Build;

namespace HWOverlay.Core.Tests;

public class KeyMetricsTests
{
    private readonly Snapshot _pc = Fixture.Snapshot();

    [Fact]
    public void Probe_fixture_yields_cpu_gpu_memory_and_five_disks()
    {
        Metrics cpu = KeyMetrics.Cpu(_pc)!;
        Assert.Equal(38, cpu.Temp);
        Assert.Equal(3.19f, cpu.Load!.Value, 0.01f);
        Assert.Equal(5491.2f, cpu.ClockMHz!.Value, 0.1f);
        Assert.Equal(17.48f, cpu.PowerW!.Value, 0.01f);

        Metrics gpu = KeyMetrics.Gpu(_pc, "/gpu-nvidia/0")!;
        Assert.Equal((41f, 0f, 300f), (gpu.Temp, gpu.Load, gpu.ClockMHz));
        Assert.Equal(7.575f, gpu.PowerW!.Value, 0.01f);

        (float used, float total) = KeyMetrics.Memory(_pc)!.Value;
        Assert.Equal(33.28f, used, 0.01f);
        Assert.Equal(63.77f, total, 0.01f);

        Assert.Equal([1839, 1190, 1065], KeyMetrics.Fans(_pc).Select(f => (int)MathF.Round(f.Value)));
        Assert.Equal([35, 35, 37, 37, 32], KeyMetrics.Disks(_pc).Select(d => (int)d.Temp!.Value));
    }

    [Fact]
    public void Ryzen_reports_temperature_and_power_under_its_own_names()
    {
        DeviceInfo ryzen = new("/amdcpu/0", "AMD Ryzen 9 9950X3D", DeviceKind.Cpu);
        Snapshot s = Snap(Dev(ryzen,
            ("CCD1 (Tdie)", Quantity.Temperature, 31), ("Core (Tctl/Tdie)", Quantity.Temperature, 45),
            ("Core #1 (SMU)", Quantity.Power, 2), ("Package", Quantity.Power, 58), ("CPU Total", Quantity.Load, 7)));
        Metrics cpu = KeyMetrics.Cpu(s)!;
        Assert.Equal((45f, 7f, 58f), (cpu.Temp, cpu.Load, cpu.PowerW));
    }

    [Theory]
    [InlineData("Core (Tctl)")]
    [InlineData("Core (Tdie)")]
    public void Older_ryzen_temperature_names(string name)
        => Assert.Equal(50, KeyMetrics.Cpu(Snap(Dev(new DeviceInfo("/amdcpu/0", "Ryzen", DeviceKind.Cpu), (name, Quantity.Temperature, 50))))!.Temp);

    [Fact]
    public void Integrated_gpu_has_no_temperature_but_has_load()
    {
        Metrics igpu = KeyMetrics.Gpu(_pc, _pc.Devices.Single(d => d.Device.Kind == DeviceKind.GpuIntegrated).Device.Id)!;
        Assert.Null(igpu.Temp);
        Assert.Equal(0, igpu.Load);
    }

    [Fact]
    public void Busiest_real_adapter_is_used_and_filters_are_ignored()
    {
        Assert.DoesNotContain(_pc.Devices, d => d.Device.Name.EndsWith("-0000", StringComparison.Ordinal));
        (float down, float up) = KeyMetrics.Network(_pc, null)!.Value;
        Assert.Equal((2629, 1252), ((int)MathF.Round(down), (int)MathF.Round(up)));
        Assert.Equal((0f, 0f), KeyMetrics.Network(_pc, "Ethernet 3"));
    }

    [Fact]
    public void Nvme_limit_sensors_are_not_used_as_temperature()
    {
        DeviceSnapshot nvme = _pc.Devices.Single(d => d.Device.Id == "/nvme/4");
        Assert.Equal(Quantity.Limit, nvme.Readings.Single(r => r.Name == "Warning Temperature").Quantity);
        Assert.Equal(Quantity.Limit, nvme.Readings.Single(r => r.Name == "Critical Temperature").Quantity);
    }

    [Fact]
    public void Distances_and_dimm_limits_are_not_temperatures()
    {
        IEnumerable<SensorReading> temps = _pc.Devices.SelectMany(d => d.Readings).Where(r => r.Quantity == Quantity.Temperature);
        Assert.DoesNotContain(temps, r => r.Name.Contains("Distance") || r.Name.Contains("Limit") || r.Name.Contains("Resolution"));
    }

    [Fact]
    public void Duplicate_disk_names_get_drive_numbers()
    {
        Assert.Equal(
            ["ST1000DM003-1ER162 (0)", "ST1000DM003-1ER162 (1)", "SanDisk SDSSDA480G (2)", "SanDisk SDSSDA480G (3)", "Samsung SSD 990 PRO 1TB"],
            KeyMetrics.Disks(_pc).Select(d => d.Label));
    }

    [Fact]
    public void RequiredDevices_excludes_network_when_net_not_listed()
    {
        DeviceInfo[] all = [Cpu, Gpu, Igpu, Ram, new("/memory/dimm/0", "DIMM", DeviceKind.Memory), Board, Ssd, Hdd, Nic];
        Assert.Equal([Cpu.Id, Board.Id, Ram.Id], KeyMetrics.RequiredDevices(all, ["cpu", "fan", "ram"]).Order());
        Assert.Equal([Hdd.Id, Nic.Id, Ssd.Id], KeyMetrics.RequiredDevices(all, ["disks", "net"]).Order());
        Assert.Equal([Ssd.Id], KeyMetrics.RequiredDevices(all, ["ssd", "nonsense"]));
    }
}
