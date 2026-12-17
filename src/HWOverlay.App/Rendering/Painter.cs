using System.Drawing;
using System.Numerics;
using HWOverlay.Core.Views;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.Mathematics;

namespace HWOverlay.App.Rendering;

/// <summary>Drawing in view units. Text is placed by its baseline, like in the design mockup.</summary>
internal sealed class Painter(Graphics graphics, ID2D1RenderTarget target) : IDisposable
{
    private const int LayoutCapacity = 256;
    private readonly record struct TextKey(string Text, string Font, float Size, bool Bold);
    private sealed record MeasuredText(TextKey Key, IDWriteTextLayout Layout, float Width, float Baseline);
    private readonly Dictionary<TextKey, LinkedListNode<MeasuredText>> _layouts = [];
    private readonly LinkedList<MeasuredText> _recent = [];
    private readonly Dictionary<(string, float, bool), IDWriteTextFormat> _formats = [];
    private readonly Dictionary<Color4, ID2D1SolidColorBrush> _brushes = [];
    private readonly ID2D1StrokeStyle _round = graphics.Direct2D.CreateStrokeStyle(new StrokeStyleProperties
    {
        StartCap = CapStyle.Round,
        EndCap = CapStyle.Round,
        LineJoin = LineJoin.Round,
    });

    private ID2D1BitmapRenderTarget? _layer;
    private FullPage? _labelPage;
    private Matrix3x2 _labelScale;

    // Only cache the labels on stable full pages. Bound native memory on large monitors.
    public void FullLabels(FullPage page)
    {
        var pixels = target.PixelSize;
        if ((long)pixels.Width * pixels.Height > 3 * 1024 * 1024)
        {
            ClearLabels();
            FullRenderer.DrawLabels(this, page);
            return;
        }
        if (_layer is null || _layer.PixelSize != pixels || _labelScale != _scale ||
            !FullRenderer.SameLabels(_labelPage!, page))
        {
            ClearLabels();
            // Vortice releases Bitmap with its owning render target. Keep both alive.
            var layer = _layer = target.CreateCompatibleRenderTarget(pixels);
            layer.TextAntialiasMode = Vortice.Direct2D1.TextAntialiasMode.Grayscale;
            using var painter = new Painter(graphics, layer);
            layer.BeginDraw();
            painter.Begin();
            painter.Scale(_scale.M11);
            FullRenderer.DrawLabels(painter, page);
            if (!layer.EndDraw().Success)
            {
                ClearLabels();
                FullRenderer.DrawLabels(this, page);
                return;
            }
            _labelPage = page;
            _labelScale = _scale;
        }
        target.Transform = Matrix3x2.Identity;
        target.DrawBitmap(_layer.Bitmap, 1, BitmapInterpolationMode.NearestNeighbor);
        target.Transform = _scale;
    }

    private void ClearLabels()
    {
        _layer?.Dispose();
        _layer = null;
        _labelPage = null;
    }

    public void Begin()
    {
        target.Transform = _scale = Matrix3x2.Identity;
        target.Clear(new Color4(0, 0, 0, 0));
    }

    private Matrix3x2 _scale = Matrix3x2.Identity;

    public void Scale(double scale) => target.Transform = _scale = Matrix3x2.CreateScale((float)scale);

    /// <summary>Moves what is drawn next by this much, before the scale.</summary>
    public void Offset(double x, double y) => target.Transform = Matrix3x2.CreateTranslation((float)x, (float)y) * _scale;

    public void FillRounded(float x, float y, float width, float height, float radius, Color4 color)
        => target.FillRoundedRectangle(new RoundedRectangle(new RectangleF(x, y, width, height), radius, radius), Brush(color));

    public void Outline(float x, float y, float width, float height, Color4 color, float thickness)
        => target.DrawRectangle(new Rect(x, y, width, height), Brush(color), thickness);

    public float Measure(string text, string font, float size, bool bold = false)
    {
        return Layout(text, font, size, bold).Width;
    }

    /// <returns>Width of the text.</returns>
    public float Text(string text, float x, float baseline, string font, float size, Color4 color, bool bold = false, bool alignRight = false)
    {
        MeasuredText layout = Layout(text, font, size, bold);
        float width = layout.Width;
        float top = baseline - layout.Baseline;
        target.DrawTextLayout(new Vector2(alignRight ? x - width : x, top), layout.Layout, Brush(color));
        return width;
    }

    /// <summary>Text that gets smaller and then shorter to fit the width.</summary>
    public void TextFit(string text, float x, float baseline, string font, float size, Color4 color, float maxWidth)
    {
        const float smallest = 0.75f;
        float needed = Measure(text, font, size);
        if (needed > maxWidth)
        {
            size = MathF.Floor(size * Math.Max(smallest, maxWidth / needed));
            while (text.Length > 2 && Measure(text, font, size) > maxWidth)
                text = text[..^2].TrimEnd() + "…";
        }
        Text(text, x, baseline, font, size, color);
    }

    /// <summary>A line with a translucent area below it, down to <paramref name="bottom"/>.</summary>
    public void Graph(IReadOnlyList<Vector2> points, float bottom, Color4 color, float thickness)
    {
        if (points.Count > 1)
        {
            using ID2D1PathGeometry area = Path([new(points[0].X, bottom), .. points, new(points[^1].X, bottom)], closed: true);
            target.FillGeometry(area, Brush(new Color4(color.R, color.G, color.B, 0.18f)));
            using ID2D1PathGeometry line = Path(points, closed: false);
            target.DrawGeometry(line, Brush(color), thickness, _round);
        }
        if (points.Count > 0)
            target.FillEllipse(new Ellipse(points[^1], thickness * 2, thickness * 2), Brush(color));
    }

    public void Dispose()
    {
        ClearLabels();
        foreach (MeasuredText item in _recent)
            item.Layout.Dispose();
        foreach (IDWriteTextFormat format in _formats.Values)
            format.Dispose();
        foreach (ID2D1SolidColorBrush brush in _brushes.Values)
            brush.Dispose();
        _round.Dispose();
    }

    private ID2D1PathGeometry Path(IReadOnlyList<Vector2> points, bool closed)
    {
        ID2D1PathGeometry path = graphics.Direct2D.CreatePathGeometry();
        using ID2D1GeometrySink sink = path.Open();
        sink.BeginFigure(points[0], closed ? FigureBegin.Filled : FigureBegin.Hollow);
        for (int i = 1; i < points.Count; i++)
            sink.AddLine(points[i]);
        sink.EndFigure(closed ? FigureEnd.Closed : FigureEnd.Open);
        sink.Close();
        return path;
    }

    private MeasuredText Layout(string text, string font, float size, bool bold)
    {
        var key = new TextKey(text, font, size, bold);
        if (_layouts.TryGetValue(key, out var hit))
        {
            _recent.Remove(hit);
            _recent.AddFirst(hit);
            return hit.Value;
        }
        if (_layouts.Count == LayoutCapacity)
        {
            MeasuredText oldest = _recent.Last!.Value;
            _recent.RemoveLast();
            _layouts.Remove(oldest.Key);
            oldest.Layout.Dispose();
        }
        if (!_formats.TryGetValue((font, size, bold), out IDWriteTextFormat? format))
        {
            format = graphics.DirectWrite.CreateTextFormat(font, bold ? FontWeight.SemiBold : FontWeight.Normal, Vortice.DirectWrite.FontStyle.Normal, size);
            format.WordWrapping = WordWrapping.NoWrap;
            _formats[(font, size, bold)] = format;
        }
        IDWriteTextLayout layout = graphics.DirectWrite.CreateTextLayout(text, format, 10000, 1000);
        try
        {
            var item = new MeasuredText(key, layout, layout.Metrics.WidthIncludingTrailingWhitespace, layout.LineMetrics[0].Baseline);
            _layouts.Add(key, _recent.AddFirst(item));
            return item;
        }
        catch
        {
            layout.Dispose();
            throw;
        }
    }

    private ID2D1SolidColorBrush Brush(Color4 color)
    {
        if (!_brushes.TryGetValue(color, out ID2D1SolidColorBrush? brush))
            _brushes[color] = brush = target.CreateSolidColorBrush(color, null);
        return brush;
    }
}
