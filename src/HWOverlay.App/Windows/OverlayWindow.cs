using System.Runtime.InteropServices;
using HWOverlay.App.Rendering;
using HWOverlay.Core;

namespace HWOverlay.App.Windows;

/// <summary>Transparent topmost window: clicks pass through it and it never takes focus.</summary>
internal sealed class OverlayWindow(Graphics graphics) : NativeWindow(BaseStyle | Native.WsExTransparent)
{
    private const int BaseStyle = Native.WsExLayered | Native.WsExNoActivate | Native.WsExToolWindow | Native.WsExTopmost;
    private const int HitCaption = 2, MouseNoActivate = 3;

    private readonly LayeredSurface _surface = new(graphics);
    private bool _movable, _resized;

    /// <summary>The user let the mouse go. The arguments are the rectangle on the virtual screen and whether the size was changed.</summary>
    public event Action<RectD, bool>? Arranged;

    /// <summary>The user has caught the window with the mouse.</summary>
    public event Action? Caught;

    /// <summary>The window got a new size while the user drags its edge.</summary>
    public event Action<RectD>? Resized;

    /// <summary>Corrects the rectangle the user drags an edge to.</summary>
    public Func<RectD, ResizeEdge, RectD>? Constrain { get; set; }

    public bool Visible { get; private set; }

    /// <summary>The mouse holds the window: new content must wait, or it would move the window back.</summary>
    public bool Dragging { get; private set; }

    /// <summary>Lets the user move the window with the mouse and resize it by the edges.</summary>
    public bool Movable
    {
        get => _movable;
        set
        {
            _movable = value;
            Native.SetWindowLongPtrW(Handle, Native.GwlExStyle, value ? BaseStyle : BaseStyle | Native.WsExTransparent);
        }
    }

    public void Present(SizeD size, PointD at, Action<Painter> draw)
    {
        _surface.Present(Handle, size, at, draw);
        if (!Visible)
        {
            Native.ShowWindow(Handle, Native.SwShowNoActivate);
            Visible = true;
        }
    }

    public void SaveFrame(string path) => _surface.Save(path);

    /// <summary>Goes back above windows that became topmost later, such as borderless games.</summary>
    public void KeepOnTop()
        => Native.SetWindowPos(Handle, Native.HwndTopmost, 0, 0, 0, 0,
            Native.SwpNoMove | Native.SwpNoSize | Native.SwpNoActivate | Native.SwpNoOwnerZOrder);

    public void Hide()
    {
        if (!Visible)
            return;
        Native.ShowWindow(Handle, Native.SwHide);
        Visible = false;
        _surface.ReleaseResources();
    }

    public override void Dispose()
    {
        base.Dispose();
        _surface.Dispose();
    }

    protected override nint? OnMessage(uint message, nint wParam, nint lParam)
    {
        switch (message)
        {
            case Native.WmMouseActivate:
                return MouseNoActivate;
            case Native.WmNcHitTest when _movable:
                return HitTest(lParam);
            case Native.WmGetMinMaxInfo:
                Marshal.WriteInt32(lParam, Native.MinTrackOffset, 1);   // the default minimum is wider than a small panel
                Marshal.WriteInt32(lParam, Native.MinTrackOffset + 4, 1);
                return 0;
            case Native.WmEnterSizeMove:
                (Dragging, _resized) = (true, false);
                Caught?.Invoke();
                return 0;
            case Native.WmSizing when Constrain is not null:
                RectD wanted = Constrain(Marshal.PtrToStructure<Native.Rect>(lParam).ToRectD(), SizingEdge((int)wParam));
                Marshal.StructureToPtr(Native.Rect.From(wanted), lParam, false);
                return 1;
            case Native.WmSize when Dragging:
                _resized = true;
                Resized?.Invoke(Place());
                return 0;
            case Native.WmExitSizeMove:
                Dragging = false;
                Arranged?.Invoke(Place(), _resized);
                return 0;
            default:
                return null;
        }
    }

    private RectD Place()
    {
        Native.GetWindowRect(Handle, out Native.Rect r);
        return r.ToRectD();
    }

    private nint HitTest(nint lParam)
    {
        RectD place = Place();
        int x = (short)(lParam & 0xFFFF), y = (short)((lParam >> 16) & 0xFFFF);
        return Resizing.EdgeAt(x - place.X, y - place.Y, new SizeD(place.Width, place.Height)) switch
        {
            ResizeEdge.Left => 10,
            ResizeEdge.Right => 11,
            ResizeEdge.Top => 12,
            ResizeEdge.Top | ResizeEdge.Left => 13,
            ResizeEdge.Top | ResizeEdge.Right => 14,
            ResizeEdge.Bottom => 15,
            ResizeEdge.Bottom | ResizeEdge.Left => 16,
            ResizeEdge.Bottom | ResizeEdge.Right => 17,
            _ => HitCaption,
        };
    }

    /// <summary>WMSZ_* to edges.</summary>
    private static ResizeEdge SizingEdge(int edge) => edge switch
    {
        1 => ResizeEdge.Left,
        2 => ResizeEdge.Right,
        3 => ResizeEdge.Top,
        4 => ResizeEdge.Top | ResizeEdge.Left,
        5 => ResizeEdge.Top | ResizeEdge.Right,
        6 => ResizeEdge.Bottom,
        7 => ResizeEdge.Bottom | ResizeEdge.Left,
        _ => ResizeEdge.Bottom | ResizeEdge.Right,
    };
}
