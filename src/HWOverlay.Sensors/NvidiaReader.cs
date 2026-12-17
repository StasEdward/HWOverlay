using System.Runtime.InteropServices;
using System.Text;
using HWOverlay.Core;

namespace HWOverlay.Sensors;

/// <summary>Standard panel metrics only. The first full read supplies the library's actual sensor ids.</summary>
internal sealed class NvidiaReader : IDisposable
{
    private readonly nint _device;
    private readonly IReadOnlyList<SensorReading> _templates;
    private bool _disposed;

    private NvidiaReader(nint device, IReadOnlyList<SensorReading> templates)
    {
        _device = device;
        _templates = templates;
    }

    public static NvidiaReader? Open(string expectedName, IReadOnlyList<SensorReading> templates)
    {
        bool initialized = false;
        try
        {
            if (Nvml.nvmlInit_v2() != 0)
                return null;
            initialized = true;
            // NVML and LibreHardwareMonitor can enumerate adapters in different orders.
            byte[] name = new byte[128];
            if (Nvml.nvmlDeviceGetCount_v2(out uint count) != 0 || count != 1 ||
                Nvml.nvmlDeviceGetHandleByIndex_v2(0, out nint device) != 0 || device == 0 ||
                Nvml.nvmlDeviceGetName(device, name, (uint)name.Length) != 0 ||
                !expectedName.Equals(Encoding.UTF8.GetString(name).TrimEnd('\0'), StringComparison.OrdinalIgnoreCase))
                return null;
            var reader = new NvidiaReader(device, templates);
            initialized = false; // reader owns this initialization
            return reader;
        }
        catch (Exception e) when (MissingApi(e))
        {
            return null;
        }
        finally
        {
            if (initialized)
                Shutdown();
        }
    }

    public IReadOnlyList<SensorReading>? Read(GpuMetrics metrics)
    {
        var readings = new List<SensorReading>(4);
        try
        {
            if (metrics.HasFlag(GpuMetrics.Temperature))
            {
                if (Nvml.nvmlDeviceGetTemperature(_device, 0, out uint temp) != 0 || temp == 0 ||
                    !Add(Quantity.Temperature, temp))
                    return null;
            }
            if (metrics.HasFlag(GpuMetrics.Load))
            {
                if (Nvml.nvmlDeviceGetUtilizationRates(_device, out var utilization) != 0 ||
                    utilization.Gpu > 100 || !Add(Quantity.Load, utilization.Gpu))
                    return null;
            }
            if (metrics.HasFlag(GpuMetrics.Clock))
            {
                if (Nvml.nvmlDeviceGetClockInfo(_device, 0, out uint mhz) != 0 || !Add(Quantity.Clock, mhz))
                    return null;
            }
            if (metrics.HasFlag(GpuMetrics.Power))
            {
                if (Nvml.nvmlDeviceGetPowerUsage(_device, out uint mw) != 0 || !Add(Quantity.Power, mw / 1000f))
                    return null;
            }
            return readings;
        }
        catch (Exception e) when (MissingApi(e))
        {
            return null;
        }

        bool Add(Quantity quantity, float value)
        {
            foreach (SensorReading sensor in _templates)
            {
                if (sensor.Quantity != quantity || !(quantity == Quantity.Power
                    ? sensor.Name is "GPU Package" or "GPU Power" : sensor.Name == "GPU Core"))
                    continue;
                readings.Add(sensor with { Value = value });
                return true;
            }
            return false;
        }
    }

    private static bool MissingApi(Exception e) => e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException;

    private static void Shutdown()
    {
        try { Nvml.nvmlShutdown(); }
        catch (Exception e) when (MissingApi(e)) { }
    }

    public void Dispose()
    {
        if (!_disposed)
            Shutdown();
        _disposed = true;
    }

    private static class Nvml
    {
        private const string Library = "nvml.dll";
        [StructLayout(LayoutKind.Sequential)]
        internal struct Utilization { public uint Gpu, Memory; }

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport(Library, ExactSpelling = true)]
        internal static extern int nvmlInit_v2();

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport(Library, ExactSpelling = true)]
        internal static extern int nvmlShutdown();

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport(Library, ExactSpelling = true)]
        internal static extern int nvmlDeviceGetCount_v2(out uint count);

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport(Library, ExactSpelling = true)]
        internal static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out nint device);

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport(Library, ExactSpelling = true)]
        internal static extern int nvmlDeviceGetName(nint device, [Out] byte[] name, uint length);

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport(Library, ExactSpelling = true)]
        internal static extern int nvmlDeviceGetTemperature(nint device, uint sensor, out uint temperature);

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport(Library, ExactSpelling = true)]
        internal static extern int nvmlDeviceGetUtilizationRates(nint device, out Utilization utilization);

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport(Library, ExactSpelling = true)]
        internal static extern int nvmlDeviceGetClockInfo(nint device, uint clock, out uint mhz);

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport(Library, ExactSpelling = true)]
        internal static extern int nvmlDeviceGetPowerUsage(nint device, out uint milliwatts);
    }
}
