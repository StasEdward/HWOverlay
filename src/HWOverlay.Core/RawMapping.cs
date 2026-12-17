using System.Globalization;
using System.Text.RegularExpressions;

namespace HWOverlay.Core;

/// <summary>Translates names used by the sensor library. Takes strings, so Core does not depend on the library.</summary>
public static partial class RawMapping
{
    /// <returns>Null for devices that only repeat another one.</returns>
    public static DeviceInfo? Device(string id, string name, string hardwareType)
    {
        DeviceKind kind = hardwareType switch
        {
            "Cpu" => DeviceKind.Cpu,
            "GpuNvidia" => DeviceKind.GpuDiscrete,
            // The library does not say which AMD graphics is built into the processor. Its names end with "Graphics"
            // ("AMD Radeon(TM) Graphics", "AMD Radeon 780M Graphics"); the names of cards do not ("AMD Radeon RX 9070 XT").
            "GpuAmd" => name.TrimEnd().EndsWith("Graphics", StringComparison.OrdinalIgnoreCase) ? DeviceKind.GpuIntegrated : DeviceKind.GpuDiscrete,
            "GpuIntel" => id.StartsWith("/gpu-intel-integrated", StringComparison.Ordinal) ? DeviceKind.GpuIntegrated : DeviceKind.GpuDiscrete,
            "Memory" => DeviceKind.Memory,
            "Motherboard" => DeviceKind.Board,
            "Storage" => DeviceKind.Storage,
            "Network" => DeviceKind.Network,
            _ => DeviceKind.Other,
        };

        // Windows lists every filter driver as an adapter with the same traffic as the real one.
        if (kind == DeviceKind.Network && FilterAdapter().IsMatch(name))
            return null;

        int? drive = null;
        if (kind == DeviceKind.Storage && int.TryParse(id.AsSpan(id.LastIndexOf('/') + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int n))
            drive = n;
        return new DeviceInfo(id, name, kind, id.StartsWith("/hdd/", StringComparison.Ordinal), drive);
    }

    /// <returns>Null when there is no value or it is measured in a better way elsewhere.</returns>
    public static SensorReading? Reading(string id, string name, string sensorType, int index, float? value, DeviceKind device)
    {
        if (value is not { } v)
            return null;

        // Disk activity and rates (51–55) come from IDiskActivity, which does not touch the drive.
        if (device == DeviceKind.Storage && index is >= 51 and <= 55 && sensorType is ("Load" or "Throughput"))
            return null;

        Quantity quantity = sensorType switch
        {
            "Temperature" => IsLimit(name) ? Quantity.Limit : Quantity.Temperature,
            "Load" or "Control" or "Humidity" => Quantity.Load,
            "Clock" => Quantity.Clock,
            "Power" => Quantity.Power,
            "Fan" => Quantity.Fan,
            "Voltage" => Quantity.Voltage,
            "Current" => Quantity.Current,
            "Data" or "SmallData" => Quantity.Data,
            "Throughput" => Quantity.Throughput,
            "Level" => Quantity.Level,
            "Factor" => Quantity.Factor,
            "Timing" => Quantity.Timing,
            _ => Quantity.Other,
        };
        if (sensorType == "SmallData")
            v /= 1024;
        return new SensorReading(id, name, quantity, index, v);
    }

    private static bool IsLimit(string name)
        => name.Contains("Distance to TjMax", StringComparison.Ordinal)
           || name.Contains("Limit", StringComparison.Ordinal)
           || name.Contains("Resolution", StringComparison.Ordinal)
           || name is "Warning Temperature" or "Critical Temperature";

    [GeneratedRegex(@"-\d{4}$")]
    private static partial Regex FilterAdapter();
}
