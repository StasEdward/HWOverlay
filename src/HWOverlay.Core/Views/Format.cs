using System.Globalization;

namespace HWOverlay.Core.Views;

public static class Format
{
    private const float Kilobyte = 1024, Megabyte = Kilobyte * 1024;

    public static string Value(Quantity quantity, float value) => quantity switch
    {
        Quantity.Temperature or Quantity.Limit => $"{Number(value, "0")}°C",
        Quantity.Load or Quantity.Level => $"{Number(value, "0")}%",
        Quantity.Clock => value >= 1000 ? $"{Number(value / 1000, "0.0")} ГГц" : $"{Number(value, "0")} МГц",
        Quantity.Power => $"{Number(value, "0")} Вт",
        Quantity.Fan => $"{Number(value, "0")} об/мин",
        Quantity.Voltage => $"{Number(value, "0.00")} В",
        Quantity.Current => $"{Number(value, "0.0")} А",
        Quantity.Data => $"{Number(value, "0.0")} ГБ",
        Quantity.Throughput => Throughput(value),
        Quantity.Timing => $"{Number(value, "0.00")} нс",
        _ => Number(value, "0.##"),
    };

    public static string Memory(float used, float total) => $"{Number(used, "0.0")} / {Number(total, "0")} ГБ";

    private static string Throughput(float value) => value switch
    {
        >= Megabyte => $"{Number(value / Megabyte, "0.0")} МБ/с",
        >= Kilobyte => $"{Number(value / Kilobyte, "0.0")} КБ/с",
        _ => $"{Number(value, "0")} Б/с",
    };

    private static string Number(float value, string format) => value.ToString(format, CultureInfo.InvariantCulture);
}
