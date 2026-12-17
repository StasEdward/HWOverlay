namespace HWOverlay.Core;

[Flags]
public enum GpuMetrics { None = 0, Temperature = 1, Load = 2, Clock = 4, Power = 8, Connector = 16, AllSensors = 32 }

public interface ISensorSource : IDisposable
{
    IReadOnlyList<DeviceInfo> Devices { get; }
    bool DriverAvailable { get; }
    IReadOnlyList<SensorReading> Read(string deviceId);
    IReadOnlyList<SensorReading> ReadGpu(string deviceId, GpuMetrics metrics) => Read(deviceId);

    /// <summary>Called before every poll: attach devices that became available.</summary>
    void Refresh() { }
    void Refresh(bool needStorage) => Refresh();
}

/// <summary>Cumulative disk counters. Times are in 100 ns units.</summary>
public record DiskSample(long BytesRead, long BytesWritten, long ReadCount, long WriteCount, long IdleTime, long QueryTime);

/// <summary>Disk activity from Windows counters. Neither call may wake a sleeping drive.</summary>
public interface IDiskActivity
{
    DiskSample? Sample(int driveNumber);
    bool IsSpunUp(int driveNumber);
}
