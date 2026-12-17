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
    private NvidiaReader? _nvidia;
    private string? _singleNvidia;
    private bool _requiresPinRead;
    private long _retryNvidia;
    private long _nextStorageCheck;
    private volatile bool _changed = true;

    /// <summary>Opens the hardware, which takes several seconds.</summary>
    public LhmSensorSource(bool needStorage = true)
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
        Refresh(needStorage);
    }

    public IReadOnlyList<DeviceInfo> Devices => _devices;

    public bool DriverAvailable { get; }

    public void Refresh() => Refresh(true);

    public void Refresh(bool needStorage)
    {
        // Attaching storage reads every disk, which would wake a sleeping HDD.
        if (needStorage && !_computer.IsStorageEnabled && Environment.TickCount64 >= _nextStorageCheck)
        {
            // Re-enumerate before attaching so a newly connected sleeping disk is protected too.
            _nextStorageCheck = Environment.TickCount64 + 30_000;
            if (DiskActivity.HardDrives().All(_disks.IsSpunUp))
            {
                _computer.IsStorageEnabled = true;
                _changed = true;
            }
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
        _nvidia?.Dispose();
        _nvidia = null;
        _retryNvidia = 0;
        _requiresPinRead = false;
        var nvidia = hardwareById.Where(pair => pair.Value[0].HardwareType == HardwareType.GpuNvidia).ToArray();
        _singleNvidia = nvidia.Length == 1 ? nvidia[0].Key : null;
        (_hardware, _devices) = (hardwareById, devices);
    }

    public IReadOnlyList<SensorReading> ReadGpu(string deviceId, GpuMetrics metrics)
    {
        if (deviceId != _singleNvidia || metrics == GpuMetrics.None || metrics.HasFlag(GpuMetrics.AllSensors) ||
            Environment.TickCount64 < _retryNvidia)
            return Read(deviceId);

        if (_requiresPinRead && metrics.HasFlag(GpuMetrics.Connector))
            return Read(deviceId);

        if (_nvidia is null)
        {
            var initial = Read(deviceId);
            // Keep pin monitoring on LHM even when a supported card initially has no current values.
            _requiresPinRead = _hardware[deviceId][0].Name.Contains("5090", StringComparison.Ordinal) ||
                _hardware[deviceId].Any(h => h.Sensors.Any(s => s.Name.StartsWith("12VHPWR Pin ", StringComparison.Ordinal)));
            if (_requiresPinRead && metrics.HasFlag(GpuMetrics.Connector))
                return initial;
            _nvidia = NvidiaReader.Open(_hardware[deviceId][0].Name, initial);
            if (_nvidia is null)
                _retryNvidia = Environment.TickCount64 + 60_000;
            return initial;
        }

        if (_nvidia.Read(metrics) is { } values)
            return values;

        _nvidia.Dispose();
        _nvidia = null;
        _retryNvidia = Environment.TickCount64 + 60_000;
        return Read(deviceId);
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

    public void Dispose()
    {
        _nvidia?.Dispose();
        _computer.Close();
    }

    private static bool CanOpenDriver()
    {
        using SafeFileHandle handle = DeviceIo.Open(@"\\?\GLOBALROOT\Device\PawnIO", DeviceIo.GenericReadWrite);
        return !handle.IsInvalid;
    }
}
