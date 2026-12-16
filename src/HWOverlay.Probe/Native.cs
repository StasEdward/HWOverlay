using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace HWOverlay.Probe;

internal static class Native
{
    private const uint ShareReadWrite = 3;
    private const uint OpenExisting = 3;
    private const uint GenericReadWrite = 0xC0000000;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetDevicePowerState(SafeFileHandle device, [MarshalAs(UnmanagedType.Bool)] out bool on);

    /// <summary>Opens the PawnIO device. Returns 0 on success, otherwise the Win32 error.</summary>
    public static int TryOpenPawnIo()
    {
        using SafeFileHandle handle = CreateFileW(@"\\?\GLOBALROOT\Device\PawnIO", GenericReadWrite, ShareReadWrite, 0, OpenExisting, 0, 0);
        return handle.IsInvalid ? Marshal.GetLastWin32Error() : 0;
    }

    /// <summary>Spin state of a physical drive; access 0 does not wake it. Null when unknown.</summary>
    public static bool? IsSpunUp(int drive)
    {
        using SafeFileHandle handle = CreateFileW($@"\\.\PhysicalDrive{drive}", 0, ShareReadWrite, 0, OpenExisting, 0, 0);
        if (handle.IsInvalid)
            return null;
        return GetDevicePowerState(handle, out bool on) ? on : null;
    }
}
