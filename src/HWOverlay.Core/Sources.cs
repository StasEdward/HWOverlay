namespace HWOverlay.Core;

public interface ISensorSource : IDisposable
{
    IReadOnlyList<DeviceInfo> Devices { get; }
    bool DriverAvailable { get; }
    IReadOnlyList<SensorReading> Read(string deviceId);

    /// <summary>Called before every poll: attach devices that became available.</summary>
    void Refresh() { }
}

/// <summary>Cumulative disk counters. Times are in 100 ns units.</summary>
public record DiskSample(long BytesRead, long BytesWritten, long ReadCount, long WriteCount, long IdleTime, long QueryTime);

/// <summary>Disk activity from Windows counters. Neither call may wake a sleeping drive.</summary>
public interface IDiskActivity
{
    DiskSample? Sample(int driveNumber);
    bool IsSpunUp(int driveNumber);
}
