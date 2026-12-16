using System.Globalization;
using HWOverlay.Core.Settings;

namespace HWOverlay.Core.Views;

/// <param name="Fill">Height of the bar, 0 to 1.</param>
public record PinBar(Cell Value, double Fill);

/// <param name="Limit">Height of the limit line, on the same scale as the bars.</param>
public record ConnectorCard(Cell Title, Cell Total, Cell? Power, IReadOnlyList<PinBar> Pins, double Limit) : Card;

/// <summary>
/// Currents of the 12V-2x6 connector. Only cards that measure every pin report them: the sensor library
/// knows ASUS ROG Astral and Matrix RTX 5090.
/// </summary>
public static class Connector
{
    private const string PinPrefix = "12VHPWR Pin ", TotalName = "12VHPWR Connector";

    /// <summary>Space above the limit line, as a share of the limit.</summary>
    private const double Headroom = 1.25;

    /// <summary>Below this average current the pins differ by chance.</summary>
    private const float MinAverage = 2;

    private const float HighShare = 1.5f, LowShare = 0.5f;

    private static readonly Threshold DefaultLimit = AppSettings.Default.Thresholds["pin"];

    public static bool IsPin(SensorReading r) => r.Quantity == Quantity.Current && r.Name.StartsWith(PinPrefix, StringComparison.Ordinal);

    public static Severity OverloadOf(float amps, AppSettings settings)
    {
        Threshold limit = LimitOf(settings);
        return amps >= limit.Critical ? Severity.Critical : amps >= limit.Warn ? Severity.Warning : Severity.Normal;
    }

    public static ConnectorCard? Card(Snapshot s, AppSettings settings)
    {
        if (Read(s, settings) is not { } c)
            return null;

        double full = LimitOf(settings).Critical * Headroom;
        Severity overload = c.Pins.Max(p => OverloadOf(p.Amps, settings));
        Cell title = overload == Severity.Critical ? new Cell("12V-2x6: перегрузка контакта", Severity.Critical)
            : c.Uneven ? new Cell("12V-2x6: перекос нагрузки", Severity.Warning)
            : overload == Severity.Warning ? new Cell("12V-2x6: близко к пределу", Severity.Warning)
            : new Cell("Разъём 12V-2x6");
        return new ConnectorCard(
            title,
            new Cell(Format.Value(Quantity.Current, c.Total)),
            c.Watts is { } w ? new Cell(Format.Value(Quantity.Power, w)) : null,
            [.. c.Pins.Select(p => new PinBar(new Cell(p.Amps.ToString("0.0", CultureInfo.InvariantCulture), p.Severity), Math.Clamp(p.Amps / full, 0, 1)))],
            1 / Headroom);
    }

    public static IReadOnlyList<Cell> Cells(Snapshot s, AppSettings settings)
    {
        if (Read(s, settings) is not { } c)
            return [];

        var cells = new List<Cell> { new(Format.Value(Quantity.Current, c.Total)) };
        if (c.Watts is { } w)
            cells.Add(new Cell(Format.Value(Quantity.Power, w)));
        cells.Add(new Cell($"макс {Format.Value(Quantity.Current, c.Pins.Max(p => p.Amps))}", c.Pins.Max(p => p.Severity)));
        return cells;
    }

    private static Reading? Read(Snapshot s, AppSettings settings)
    {
        DeviceSnapshot? gpu = s.Devices.FirstOrDefault(d => d.Device.Kind == DeviceKind.GpuDiscrete && d.Readings.Any(IsPin));
        if (gpu is null)
            return null;

        float[] amps = [.. gpu.Readings.Where(IsPin).OrderBy(r => r.Index).Select(r => r.Value)];
        float average = amps.Average();
        bool IsOdd(float a) => average >= MinAverage && (a >= average * HighShare || a <= average * LowShare);
        return new Reading(
            [.. amps.Select(a => (a, OverloadOf(a, settings) is var o && o == Severity.Normal && IsOdd(a) ? Severity.Warning : o))],
            amps.Any(IsOdd),
            gpu.Readings.FirstOrDefault(r => r.Quantity == Quantity.Current && r.Name == TotalName)?.Value ?? amps.Sum(),
            gpu.Readings.FirstOrDefault(r => r.Quantity == Quantity.Power && r.Name == TotalName)?.Value);
    }

    private static Threshold LimitOf(AppSettings settings) => settings.Thresholds.GetValueOrDefault("pin") is { Critical: > 0 } t ? t : DefaultLimit;

    private sealed record Reading(IReadOnlyList<(float Amps, Severity Severity)> Pins, bool Uneven, float Total, float? Watts);
}
