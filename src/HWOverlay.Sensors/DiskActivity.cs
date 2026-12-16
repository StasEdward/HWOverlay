using System.Runtime.InteropServices;
using HWOverlay.Core;
using Microsoft.Win32.SafeHandles;

namespace HWOverlay.Sensors;

/// <summary>
/// Windows disk counters. Drives are opened without read or write access: such a handle
/// neither wakes a drive nor needs administrator rights.
/// </summary>
public sealed class DiskActivity : IDiskActivity
{
    private const uint IoctlDiskPerformance = 0x70020;
    private const uint IoctlStorageQueryProperty = 0x2D1400;
    private const int SeekPenaltyProperty = 7;
    private const int MaxDrives = 32;

    public DiskSample? Sample(int driveNumber)
    {
        using SafeFileHandle drive = Open(driveNumber);
        if (drive.IsInvalid || !DeviceIo.DeviceIoControl(drive, IoctlDiskPerformance, 0, 0,
                out DeviceIo.DiskPerformance p, (uint)Marshal.SizeOf<DeviceIo.DiskPerformance>(), out _, 0))
            return null;
        return new DiskSample(p.BytesRead, p.BytesWritten, p.ReadCount, p.WriteCount, p.IdleTime, p.QueryTime);
    }

    public bool IsSpunUp(int driveNumber)
    {
        using SafeFileHandle drive = Open(driveNumber);
        return !drive.IsInvalid && DeviceIo.GetDevicePowerState(drive, out bool on) && on;
    }

    /// <summary>Numbers of drives with moving heads.</summary>
    public static IReadOnlyList<int> HardDrives()
    {
        var result = new List<int>();
        var query = new DeviceIo.StoragePropertyQuery { PropertyId = SeekPenaltyProperty };
        for (int n = 0; n < MaxDrives; n++)
        {
            using SafeFileHandle drive = Open(n);
            if (!drive.IsInvalid
                && DeviceIo.DeviceIoControl(drive, IoctlStorageQueryProperty, query, (uint)Marshal.SizeOf<DeviceIo.StoragePropertyQuery>(),
                    out DeviceIo.SeekPenalty penalty, (uint)Marshal.SizeOf<DeviceIo.SeekPenalty>(), out _, 0)
                && penalty.IncursSeekPenalty != 0)
                result.Add(n);
        }
        return result;
    }

    private static SafeFileHandle Open(int driveNumber) => DeviceIo.Open($@"\\.\PhysicalDrive{driveNumber}", 0);
}
