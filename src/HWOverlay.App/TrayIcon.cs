using System.Runtime.InteropServices;
using HWOverlay.App.Windows;

namespace HWOverlay.App;

internal sealed record MenuItem(string Text, Action? Run, bool Checked = false)
{
    public static MenuItem Separator { get; } = new("", null);
}

internal sealed class TrayIcon : IDisposable
{
    private const uint Add = 0, Modify = 1, Delete = 2;
    private const uint HasMessage = 1, HasIcon = 2, HasTip = 4, HasInfo = 0x10;
    private const uint MenuSeparator = 0x800, MenuChecked = 8, MenuDisabled = 2;
    private const uint ReturnCommand = 0x100, RightButton = 2;
    private const int ApplicationIcon = 32512;

    private readonly nint _window;
    private Native.NotifyIconData _data;

    public TrayIcon(nint window, uint callbackMessage)
    {
        _window = window;
        nint icon = Native.LoadIconW(Native.GetModuleHandleW(null), ApplicationIcon);
        _data = new Native.NotifyIconData
        {
            Size = (uint)Marshal.SizeOf<Native.NotifyIconData>(),
            Window = window,
            Id = 1,
            CallbackMessage = callbackMessage,
            Icon = icon != 0 ? icon : Native.LoadIconW(0, ApplicationIcon),
            Tip = "HWOverlay",
            Info = "",
            InfoTitle = "",
        };
        Show();
    }

    /// <summary>Also called when Explorer restarts and forgets all icons.</summary>
    public void Show() => Send(Add, HasMessage | HasIcon | HasTip);

    public void Notify(string text)
    {
        _data.InfoTitle = "HWOverlay";
        _data.Info = text.Length > 255 ? text[..255] : text;
        Send(Modify, HasInfo);
    }

    public void OpenMenu(IReadOnlyList<MenuItem> items)
    {
        nint menu = Native.CreatePopupMenu();
        for (int i = 0; i < items.Count; i++)
        {
            MenuItem item = items[i];
            uint flags = ReferenceEquals(item, MenuItem.Separator) ? MenuSeparator : (item.Checked ? MenuChecked : 0) | (item.Run is null ? MenuDisabled : 0);
            Native.AppendMenuW(menu, flags, i + 1, item.Text);
        }
        Native.GetCursorPos(out Native.Point at);
        Native.SetForegroundWindow(_window);   // without it the menu stays open after a click elsewhere
        int chosen = Native.TrackPopupMenu(menu, ReturnCommand | RightButton, at.X, at.Y, 0, _window, 0);
        Native.PostMessageW(_window, Native.WmNull, 0, 0);
        Native.DestroyMenu(menu);
        if (chosen > 0)
            items[chosen - 1].Run?.Invoke();
    }

    public void Dispose() => Send(Delete, 0);

    private void Send(uint message, uint flags)
    {
        _data.Flags = flags;
        Native.Shell_NotifyIconW(message, _data);
    }
}
