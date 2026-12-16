using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace HWOverlay.Sensors;

internal static class DeviceIo
{
    public const uint GenericReadWrite = 0xC0000000;
    private const uint ShareReadWrite = 3;
    private const uint OpenExisting = 3;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetDevicePowerState(SafeFileHandle device, [MarshalAs(UnmanagedType.Bool)] out bool on);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool DeviceIoControl(SafeFileHandle device, uint code, nint input, uint inputSize,
        out DiskPerformance output, uint outputSize, out uint returned, nint overlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool DeviceIoControl(SafeFileHandle device, uint code, in StoragePropertyQuery input, uint inputSize,
        out SeekPenalty output, uint outputSize, out uint returned, nint overlapped);

    public static SafeFileHandle Open(string path, uint access) => CreateFileW(path, access, ShareReadWrite, 0, OpenExisting, 0, 0);

    /// <summary>DISK_PERFORMANCE</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct DiskPerformance
    {
        public long BytesRead, BytesWritten, ReadTime, WriteTime, IdleTime;
        public uint ReadCount, WriteCount, QueueDepth, SplitCount;
        public long QueryTime;
        public uint StorageDeviceNumber;
        private readonly ulong _managerName0, _managerName1;
    }

    /// <summary>STORAGE_PROPERTY_QUERY</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct StoragePropertyQuery
    {
        public int PropertyId, QueryType;
        public byte Parameters;
    }

    /// <summary>DEVICE_SEEK_PENALTY_DESCRIPTOR</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct SeekPenalty
    {
        public uint Version, Size;
        public byte IncursSeekPenalty;
    }
}
