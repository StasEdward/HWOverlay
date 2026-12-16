using System.Runtime.InteropServices;
using HWOverlay.Core;

namespace HWOverlay.App.Windows;

internal static class Monitors
{
    private const uint PrimaryFlag = 1;

    public static IReadOnlyList<MonitorArea> All()
    {
        var result = new List<MonitorArea>();
        Native.EnumDisplayMonitors(0, 0, (monitor, _, _, _) =>
        {
            var info = new Native.MonitorInfoEx { Size = (uint)Marshal.SizeOf<Native.MonitorInfoEx>() };
            if (Native.GetMonitorInfoW(monitor, ref info))
            {
                double dpi = Native.GetDpiForMonitor(monitor, 0, out uint x, out _) == 0 ? x / 96.0 : 1;
                Native.Rect w = info.Work;
                result.Add(new MonitorArea(info.Device, (info.Flags & PrimaryFlag) != 0,
                    new RectD(w.Left, w.Top, w.Right - w.Left, w.Bottom - w.Top), dpi));
            }
            return true;
        }, 0);
        return result;
    }
}
