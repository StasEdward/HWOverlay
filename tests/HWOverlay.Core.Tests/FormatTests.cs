using System.Globalization;
using HWOverlay.Core.Views;

namespace HWOverlay.Core.Tests;

public class FormatTests
{
    [Theory]
    [InlineData(Quantity.Temperature, 62.4f, "62°C")]
    [InlineData(Quantity.Load, 18.2f, "18%")]
    [InlineData(Quantity.Clock, 5400f, "5.4 GHz")]
    [InlineData(Quantity.Clock, 300f, "300 MHz")]
    [InlineData(Quantity.Power, 84.3f, "84 W")]
    [InlineData(Quantity.Fan, 1180f, "1180 RPM")]
    [InlineData(Quantity.Voltage, 12.06f, "12.06 V")]
    [InlineData(Quantity.Data, 21.43f, "21.4 GB")]
    [InlineData(Quantity.Throughput, 13212057f, "12.6 MB/s")]
    [InlineData(Quantity.Throughput, 2629f, "2.6 KB/s")]
    [InlineData(Quantity.Throughput, 0f, "0 B/s")]
    [InlineData(Quantity.Level, 99f, "99%")]
    [InlineData(Quantity.Factor, 45760f, "45760")]
    [InlineData(Quantity.Timing, 16.666f, "16.67 ns")]
    public void Formats_values(Quantity quantity, float value, string expected)
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ru-RU");
        try
        {
            Assert.Equal(expected, Format.Value(quantity, value));
            Assert.Equal("21.4 / 64 GB", Format.Memory(21.43f, 63.77f));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }
}
