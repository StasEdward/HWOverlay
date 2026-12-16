namespace HWOverlay.Core;

[Flags]
public enum ResizeEdge { None = 0, Left = 1, Top = 2, Right = 4, Bottom = 8 }

/// <summary>Geometry of resizing a panel with the mouse. Proportions are kept, because resizing means scaling the content.</summary>
public static class Resizing
{
    private const double Grip = 16;

    /// <param name="x">Mouse position inside the panel.</param>
    public static ResizeEdge EdgeAt(double x, double y, SizeD size)
    {
        // A third of a small panel is left for moving it.
        double gripX = Math.Min(Grip, size.Width / 3), gripY = Math.Min(Grip, size.Height / 3);
        ResizeEdge edge = ResizeEdge.None;
        if (x < gripX)
            edge |= ResizeEdge.Left;
        else if (x >= size.Width - gripX)
            edge |= ResizeEdge.Right;
        if (y < gripY)
            edge |= ResizeEdge.Top;
        else if (y >= size.Height - gripY)
            edge |= ResizeEdge.Bottom;
        return edge;
    }

    /// <summary>Corrects the rectangle proposed by the mouse. The corner or side opposite to the dragged one stays in place.</summary>
    /// <param name="content">Size of the content at scale 1.</param>
    public static RectD Fit(RectD proposed, ResizeEdge edge, SizeD content, double minScale, double maxScale)
    {
        double scale = ScaleOf(proposed, edge, content, minScale, maxScale);
        return Anchor(proposed, edge, new SizeD(content.Width * scale, content.Height * scale));
    }

    /// <summary>The scale the mouse asks for.</summary>
    public static double ScaleOf(RectD proposed, ResizeEdge edge, SizeD content, double minScale, double maxScale)
    {
        double byWidth = proposed.Width / content.Width, byHeight = proposed.Height / content.Height;
        bool horizontal = (edge & (ResizeEdge.Left | ResizeEdge.Right)) != 0, vertical = (edge & (ResizeEdge.Top | ResizeEdge.Bottom)) != 0;
        double scale = horizontal && vertical ? Math.Max(byWidth, byHeight) : horizontal ? byWidth : byHeight;
        return Math.Clamp(scale, minScale, Math.Max(minScale, maxScale));
    }

    /// <summary>Gives the rectangle another size without moving the side or corner opposite to the dragged one.</summary>
    public static RectD Anchor(RectD proposed, ResizeEdge edge, SizeD size) => new(
        edge.HasFlag(ResizeEdge.Left) ? proposed.Right - size.Width : proposed.X,
        edge.HasFlag(ResizeEdge.Top) ? proposed.Bottom - size.Height : proposed.Y,
        size.Width, size.Height);
}
