using System.Drawing;
using System.Numerics;
using Vortice.Direct2D1;
using Vortice.DirectWrite;
using Vortice.Mathematics;

namespace HWOverlay.App.Rendering;

/// <summary>Drawing in view units. Text is placed by its baseline, like in the design mockup.</summary>
internal sealed class Painter(Graphics graphics, ID2D1RenderTarget target) : IDisposable
{
    private readonly Dictionary<(string, float, bool), IDWriteTextFormat> _formats = [];
    private readonly Dictionary<Color4, ID2D1SolidColorBrush> _brushes = [];
    private readonly ID2D1StrokeStyle _round = graphics.Direct2D.CreateStrokeStyle(new StrokeStyleProperties
    {
        StartCap = CapStyle.Round,
        EndCap = CapStyle.Round,
        LineJoin = LineJoin.Round,
    });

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
        using IDWriteTextLayout layout = Layout(text, font, size, bold);
        return layout.Metrics.WidthIncludingTrailingWhitespace;
    }

    /// <returns>Width of the text.</returns>
    public float Text(string text, float x, float baseline, string font, float size, Color4 color, bool bold = false, bool alignRight = false)
    {
        using IDWriteTextLayout layout = Layout(text, font, size, bold);
        float width = layout.Metrics.WidthIncludingTrailingWhitespace;
        float top = baseline - layout.LineMetrics[0].Baseline;
        target.DrawTextLayout(new Vector2(alignRight ? x - width : x, top), layout, Brush(color));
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

    private IDWriteTextLayout Layout(string text, string font, float size, bool bold)
    {
        if (!_formats.TryGetValue((font, size, bold), out IDWriteTextFormat? format))
        {
            format = graphics.DirectWrite.CreateTextFormat(font, bold ? FontWeight.SemiBold : FontWeight.Normal, Vortice.DirectWrite.FontStyle.Normal, size);
            format.WordWrapping = WordWrapping.NoWrap;
            _formats[(font, size, bold)] = format;
        }
        return graphics.DirectWrite.CreateTextLayout(text, format, 10000, 1000);
    }

    private ID2D1SolidColorBrush Brush(Color4 color)
    {
        if (!_brushes.TryGetValue(color, out ID2D1SolidColorBrush? brush))
            _brushes[color] = brush = target.CreateSolidColorBrush(color, null);
        return brush;
    }
}
