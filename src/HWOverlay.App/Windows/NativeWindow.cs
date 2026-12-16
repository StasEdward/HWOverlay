using System.ComponentModel;
using System.Runtime.InteropServices;

namespace HWOverlay.App.Windows;

/// <summary>A Win32 window whose messages go to an instance method. UI thread only.</summary>
internal abstract class NativeWindow : IDisposable
{
    private const string ClassName = "HWOverlayWindow";

    // Static: the delegate must outlive every window.
    private static readonly Native.WndProc Procedure = Dispatch;
    private static readonly Dictionary<nint, NativeWindow> Windows = [];
    private static bool _registered;

    protected NativeWindow(int exStyle)
    {
        nint instance = Native.GetModuleHandleW(null);
        if (!_registered)
        {
            var c = new Native.WndClassEx
            {
                Size = (uint)Marshal.SizeOf<Native.WndClassEx>(),
                WndProc = Marshal.GetFunctionPointerForDelegate(Procedure),
                Instance = instance,
                Cursor = Native.LoadCursorW(0, 32512),
                ClassName = ClassName,
            };
            if (Native.RegisterClassExW(c) == 0)
                throw new Win32Exception();
            _registered = true;
        }
        Handle = Native.CreateWindowExW(exStyle, ClassName, "HWOverlay", Native.WsPopup, 0, 0, 0, 0, 0, 0, instance, 0);
        if (Handle == 0)
            throw new Win32Exception();
        Windows[Handle] = this;
    }

    public nint Handle { get; }

    /// <returns>Null to let Windows handle the message.</returns>
    protected abstract nint? OnMessage(uint message, nint wParam, nint lParam);

    /// <summary>An exception must not travel through Windows code, so it ends here.</summary>
    protected virtual void OnError(Exception e) { }

    public virtual void Dispose()
    {
        Windows.Remove(Handle);
        Native.DestroyWindow(Handle);
    }

    private static nint Dispatch(nint window, uint message, nint wParam, nint lParam)
    {
        if (Windows.TryGetValue(window, out NativeWindow? target))
        {
            try
            {
                if (target.OnMessage(message, wParam, lParam) is { } result)
                    return result;
            }
            catch (Exception e)
            {
                target.OnError(e);
            }
        }
        return Native.DefWindowProcW(window, message, wParam, lParam);
    }
}
