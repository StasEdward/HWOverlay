using HWOverlay.Core.Settings;

namespace HWOverlay.Core;

public readonly record struct PointD(double X, double Y);

public readonly record struct SizeD(double Width, double Height);

public readonly record struct RectD(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;
    public double Bottom => Y + Height;
}

public enum OverlayView { Minimal, Cards, Full }

/// <param name="Work">Work area in virtual-screen pixels.</param>
/// <param name="DpiScale">1 at 96 DPI.</param>
public record MonitorArea(string Name, bool Primary, RectD Work, double DpiScale = 1);

public static class Placement
{
    private const double Margin = 16, CardsRight = 40, CardsTop = 32;

    /// <summary>The monitor a view belongs to, or null when the chosen one is disconnected and the view must hide.</summary>
    public static MonitorArea? MonitorOf(ViewSettings view, IReadOnlyList<MonitorArea> monitors, OverlayView kind)
    {
        if (view.Monitor is { } name)
            return monitors.FirstOrDefault(m => m.Name == name);
        MonitorArea? primary = monitors.FirstOrDefault(m => m.Primary) ?? monitors.FirstOrDefault();
        return kind == OverlayView.Cards ? monitors.FirstOrDefault(m => !m.Primary) ?? primary : primary;
    }

    /// <summary>The monitor a panel was dropped on, or the closest one, for example when it landed on the taskbar.</summary>
    public static MonitorArea? Nearest(RectD place, IReadOnlyList<MonitorArea> monitors)
    {
        double x = place.X + place.Width / 2, y = place.Y + place.Height / 2;
        return monitors.MinBy(m =>
        {
            double dx = Math.Max(0, Math.Max(m.Work.X - x, x - m.Work.Right)), dy = Math.Max(0, Math.Max(m.Work.Y - y, y - m.Work.Bottom));
            return dx * dx + dy * dy;
        });
    }

    /// <returns>Top-left corner in virtual-screen pixels.</returns>
    public static PointD? Resolve(ViewSettings view, SizeD size, IReadOnlyList<MonitorArea> monitors, OverlayView kind)
    {
        if (MonitorOf(view, monitors, kind) is not { } monitor)
            return null;

        RectD work = monitor.Work;
        (double x, double y) = kind switch
        {
            OverlayView.Cards => (work.Width - size.Width - CardsRight, CardsTop),
            OverlayView.Full => (Margin, Margin),
            _ => (work.Width - size.Width - Margin, Margin),
        };
        return new PointD(
            work.X + Fit(view.X ?? x, size.Width, work.Width),
            work.Y + Fit(view.Y ?? y, size.Height, work.Height));
    }

    /// <summary>Place and scale of the cards when the user has not moved them: at the right edge, but not over the minimal panel.</summary>
    /// <param name="content">Size at scale 1.</param>
    /// <param name="minimal">Where the minimal panel is, if it is shown.</param>
    public static (PointD At, double Scale) DefaultCards(SizeD content, double scale, RectD work, RectD? minimal)
    {
        const double tooSmall = 0.6;
        double full = Math.Min(scale, (work.Height - CardsTop * 2) / content.Height);
        RectD place = At(full, work.Right - CardsRight, work.Y + CardsTop);
        if (minimal is not { } m || !Overlap(place, m))
            return (new PointD(place.X, place.Y), full);

        double top = m.Bottom + Margin, below = Math.Min(full, (work.Bottom - Margin - top) / content.Height);
        if (below >= full * tooSmall)
        {
            place = At(below, work.Right - CardsRight, top);
            return (new PointD(place.X, place.Y), below);
        }
        RectD left = At(full, m.X - Margin, work.Y + CardsTop);
        return left.X >= work.X ? (new PointD(left.X, left.Y), full) : (new PointD(place.X, place.Y), full);

        RectD At(double s, double right, double y) => new(right - content.Width * s, y, content.Width * s, content.Height * s);
    }

    /// <summary>Enables a view. If its monitor is gone, it returns to the default place, otherwise it would stay invisible.</summary>
    public static ViewSettings TurnOn(ViewSettings view, IReadOnlyList<MonitorArea> monitors)
        => view.Monitor is { } name && monitors.All(m => m.Name != name)
            ? view with { Enabled = true, Monitor = null, X = null, Y = null }
            : view with { Enabled = true };

    private static bool Overlap(RectD a, RectD b) => a.X < b.Right && b.X < a.Right && a.Y < b.Bottom && b.Y < a.Bottom;

    private static double Fit(double position, double size, double available) => Math.Max(0, Math.Min(position, available - size));
}

/// <summary>
/// Decides when overlays go back above other topmost windows. Once per foreground window is enough
/// for borderless games; doing it all the time would cover open menus and tooltips.
/// </summary>
public class RaisePolicy
{
    private nint _raisedFor;

    public bool ShouldRaise(nint foreground, bool menuOpen)
    {
        if (menuOpen || foreground == _raisedFor)
            return false;
        _raisedFor = foreground;
        return true;
    }
}
