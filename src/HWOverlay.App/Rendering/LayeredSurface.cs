using System.ComponentModel;
using System.Runtime.InteropServices;
using HWOverlay.App.Windows;
using HWOverlay.Core;
using Vortice;
using Vortice.DCommon;
using Vortice.Direct2D1;
using Vortice.DXGI;

namespace HWOverlay.App.Rendering;

/// <summary>
/// Draws with Direct2D into a bitmap and hands it to a layered window. At one frame per second
/// a swap chain is not worth its memory, and software rendering leaves the GPU asleep.
/// </summary>
internal sealed class LayeredSurface(Graphics graphics) : IDisposable
{
    private nint _dc, _bitmap, _previous, _bits;
    private Native.Size _size;
    private ID2D1DCRenderTarget? _target;
    private Painter? _painter;

    public void Present(nint window, SizeD size, PointD at, Action<Painter> draw)
    {
        var pixels = new Native.Size { Width = Math.Max(1, (int)Math.Ceiling(size.Width)), Height = Math.Max(1, (int)Math.Ceiling(size.Height)) };
        if (pixels.Width != _size.Width || pixels.Height != _size.Height)
            CreateBitmap(pixels);

        if (!TryDraw(draw))
        {
            ReleaseTarget();   // the target was lost: recreate it once
            if (!TryDraw(draw))
                throw new InvalidOperationException("Direct2D could not draw the overlay.");
        }

        var position = new Native.Point { X = (int)Math.Round(at.X), Y = (int)Math.Round(at.Y) };
        var blend = new Native.BlendFunction { SourceConstantAlpha = 255, AlphaFormat = 1 };
        if (!Native.UpdateLayeredWindow(window, 0, position, pixels, _dc, default, 0, blend, Native.UlwAlpha))
            throw new Win32Exception();
    }

    /// <summary>Saves the last frame as a 32-bit BMP with premultiplied alpha, for checking the drawing in --demo.</summary>
    public void Save(string path)
    {
        const int headers = 54;
        var pixels = new byte[_size.Width * _size.Height * 4];
        Marshal.Copy(_bits, pixels, 0, pixels.Length);
        using var writer = new BinaryWriter(File.Create(path));
        writer.Write((ushort)0x4D42);
        writer.Write(headers + pixels.Length);
        writer.Write(0);
        writer.Write(headers);
        writer.Write(40);
        writer.Write(_size.Width);
        writer.Write(-_size.Height);
        writer.Write((ushort)1);
        writer.Write((ushort)32);
        writer.Write(new byte[24]);
        writer.Write(pixels);
    }

    public void Dispose() => ReleaseResources();

    public void ReleaseResources()
    {
        ReleaseTarget();
        ReleaseBitmap();
    }

    private bool TryDraw(Action<Painter> draw)
    {
        if (_target is null)
        {
            _target = graphics.Direct2D.CreateDCRenderTarget(new RenderTargetProperties(
                RenderTargetType.Software, new PixelFormat(Format.B8G8R8A8_UNorm, Vortice.DCommon.AlphaMode.Premultiplied),
                96, 96, RenderTargetUsage.None, FeatureLevel.Default));
            // ClearType needs an opaque background.
            _target.TextAntialiasMode = Vortice.Direct2D1.TextAntialiasMode.Grayscale;
            _painter = new Painter(graphics, _target);
        }
        _target.BindDC(_dc, new RawRect(0, 0, _size.Width, _size.Height));
        _target.BeginDraw();
        _painter!.Begin();
        draw(_painter);
        return _target.EndDraw().Success;
    }

    private void CreateBitmap(Native.Size size)
    {
        ReleaseBitmap();
        _dc = Native.CreateCompatibleDC(0);
        var info = new Native.BitmapInfoHeader
        {
            Size = (uint)Marshal.SizeOf<Native.BitmapInfoHeader>(),
            Width = size.Width,
            Height = -size.Height,
            Planes = 1,
            BitCount = 32,
        };
        _bitmap = Native.CreateDIBSection(_dc, info, 0, out _bits, 0, 0);
        if (_bitmap == 0)
            throw new Win32Exception();
        _previous = Native.SelectObject(_dc, _bitmap);
        _size = size;
    }

    private void ReleaseBitmap()
    {
        if (_dc == 0)
            return;
        Native.SelectObject(_dc, _previous);
        Native.DeleteObject(_bitmap);
        Native.DeleteDC(_dc);
        (_dc, _bitmap, _size) = (0, 0, default);
    }

    private void ReleaseTarget()
    {
        _painter?.Dispose();
        _target?.Dispose();
        (_painter, _target) = (null, null);
    }
}
