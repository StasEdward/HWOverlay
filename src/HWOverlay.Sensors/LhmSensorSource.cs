using HWOverlay.Core;
using LibreHardwareMonitor.Hardware;
using Microsoft.Win32.SafeHandles;

namespace HWOverlay.Sensors;

/// <summary>LibreHardwareMonitor behind <see cref="ISensorSource"/>. Used from the poll thread only.</summary>
public sealed class LhmSensorSource : ISensorSource
{
    private readonly Computer _computer;
    private readonly DiskActivity _disks = new();
    private Dictionary<string, List<IHardware>> _hardware = [];
    private List<DeviceInfo> _devices = [];
    private volatile bool _changed = true;

    /// <summary>Opens the hardware, which takes several seconds.</summary>
    public LhmSensorSource()
    {
        DriverAvailable = CanOpenDriver();
        _computer = new Computer
        {
            IsCpuEnabled = true,
            IsGpuEnabled = true,
            IsMemoryEnabled = true,
            IsMotherboardEnabled = true,
            IsNetworkEnabled = true,
        };
        _computer.HardwareAdded += _ => _changed = true;
        _computer.HardwareRemoved += _ => _changed = true;
        _computer.Open();
        Refresh();
    }

    public IReadOnlyList<DeviceInfo> Devices => _devices;

    public bool DriverAvailable { get; }

    public void Refresh()
    {
        // Attaching storage reads every disk, which would wake a sleeping HDD.
        if (!_computer.IsStorageEnabled && DiskActivity.HardDrives().All(_disks.IsSpunUp))
        {
            _computer.IsStorageEnabled = true;
            _changed = true;
        }

        if (!_changed)
            return;
        _changed = false;
        try
        {
            ListDevices();
        }
        catch
        {
            _changed = true;   // the library changes its lists from another thread: try again on the next poll
            throw;
        }
    }

    private void ListDevices()
    {
        var hardwareById = new Dictionary<string, List<IHardware>>();
        var devices = new List<DeviceInfo>();
        foreach (IHardware hardware in _computer.Hardware)
        {
            string id = hardware.Identifier.ToString();
            if (RawMapping.Device(id, hardware.Name, hardware.HardwareType.ToString()) is not { } device)
                continue;
            devices.Add(device);
            hardwareById[id] = [hardware, .. hardware.SubHardware];
        }
        (_hardware, _devices) = (hardwareById, devices);
    }

    public IReadOnlyList<SensorReading> Read(string deviceId)
    {
        DeviceInfo device = _devices.First(d => d.Id == deviceId);
        var readings = new List<SensorReading>();
        foreach (IHardware hardware in _hardware[deviceId])
        {
            hardware.Update();
            foreach (ISensor sensor in hardware.Sensors)
            {
                // By default every sensor keeps 24 hours of values.
                if (sensor.ValuesTimeWindow != TimeSpan.Zero)
                    sensor.ValuesTimeWindow = TimeSpan.Zero;
                if (RawMapping.Reading(sensor.Identifier.ToString(), sensor.Name, sensor.SensorType.ToString(), sensor.Index, sensor.Value, device.Kind) is { } reading)
                    readings.Add(reading);
            }
        }
        return readings;
    }

    public void Dispose() => _computer.Close();

    private static bool CanOpenDriver()
    {
        using SafeFileHandle handle = DeviceIo.Open(@"\\?\GLOBALROOT\Device\PawnIO", DeviceIo.GenericReadWrite);
        return !handle.IsInvalid;
    }
}
