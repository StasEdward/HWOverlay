using System.Globalization;

namespace HWOverlay.Core.Views;

public static class Format
{
    private const float Kilobyte = 1024, Megabyte = Kilobyte * 1024;

    public static string Value(Quantity quantity, float value) => quantity switch
    {
        Quantity.Temperature or Quantity.Limit => $"{Number(value, "0")}°C",
        Quantity.Load or Quantity.Level => $"{Number(value, "0")}%",
        Quantity.Clock => value >= 1000 ? $"{Number(value / 1000, "0.0")} GHz" : $"{Number(value, "0")} MHz",
        Quantity.Power => $"{Number(value, "0")} W",
        Quantity.Fan => $"{Number(value, "0")} RPM",
        Quantity.Voltage => $"{Number(value, "0.00")} V",
        Quantity.Current => $"{Number(value, "0.0")} A",
        Quantity.Data => $"{Number(value, "0.0")} GB",
        Quantity.Throughput => Throughput(value),
        Quantity.Timing => $"{Number(value, "0.00")} ns",
        _ => Number(value, "0.##"),
    };

    public static string Memory(float used, float total) => $"{Number(used, "0.0")} / {Number(total, "0")} GB";

    private static string Throughput(float value) => value switch
    {
        >= Megabyte => $"{Number(value / Megabyte, "0.0")} MB/s",
        >= Kilobyte => $"{Number(value / Kilobyte, "0.0")} KB/s",
        _ => $"{Number(value, "0")} B/s",
    };

    private static string Number(float value, string format) => value.ToString(format, CultureInfo.InvariantCulture);
}
