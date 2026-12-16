using HWOverlay.Core.Settings;

namespace HWOverlay.Core.Views;

public enum Severity { Normal, Warning, Critical, Muted }

public record Cell(string Text, Severity Severity = Severity.Normal)
{
    public static Cell Temperature(float value, Threshold? limit, bool stale = false)
        => new(Format.Value(Quantity.Temperature, value), SeverityOf(value, limit, stale));

    private static Severity SeverityOf(float value, Threshold? limit, bool stale)
    {
        if (stale)
            return Severity.Muted;
        if (limit is null || value < limit.Warn)
            return Severity.Normal;
        return value >= limit.Critical ? Severity.Critical : Severity.Warning;
    }
}
