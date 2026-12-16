using System.Runtime.InteropServices;

namespace HWOverlay.SettingsWindow;

internal static class Native
{
    private const int Restore = 9;

    /// <summary>Shows the window that is already open, also when it is minimized or covered.</summary>
    public static void BringToFront(string title)
    {
        nint window = FindWindowW(null, title);
        if (window == 0)
            return;
        if (IsIconic(window))
            ShowWindow(window, Restore);
        SetForegroundWindow(window);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint FindWindowW(string? className, string title);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsIconic(nint window);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(nint window, int command);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(nint window);
}
