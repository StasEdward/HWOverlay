using System.Diagnostics;
using HWOverlay.Core;
using HWOverlay.Core.Settings;
using HWOverlay.Core.Views;
using HWOverlay.Sensors;

namespace HWOverlay.Probe;

/// <summary>Runs the real polling schedule and reports reads per device, CPU cost and HDD spin changes.</summary>
internal static class Watch
{
    public static void Run(int seconds, string? outPath)
    {
        using StreamWriter? file = outPath is null ? null : new StreamWriter(outPath) { AutoFlush = true };
        void Print(string line)
        {
            string stamped = $"{DateTime.Now:HH:mm:ss}  {line}";
            Console.WriteLine(stamped);
            file?.WriteLine(stamped);
        }

        var disks = new DiskActivity();
        using var source = new CountingSource(new LhmSensorSource());
        var scheduler = new PollScheduler(source, disks, new SensorNormalizer(new HashSet<string>()), TimeProvider.System);
        scheduler.DeviceFailed += (id, e) => Print($"FAILED {id}: {e.Message}");
        IReadOnlyList<int> hdds = DiskActivity.HardDrives();
        Print($"Driver: {source.DriverAvailable}, HDDs: {string.Join(", ", hdds)}");

        Dictionary<int, bool> spin = [];
        var process = Process.GetCurrentProcess();
        TimeSpan cpuStart = process.TotalProcessorTime;
        var clock = Stopwatch.StartNew();
        TimeSpan nextReport = TimeSpan.FromSeconds(5);
        Snapshot snapshot = new([], false);

        while (clock.Elapsed.TotalSeconds < seconds)
        {
            scheduler.VisibleDevices = source.Devices.Select(d => d.Id).ToHashSet();
            snapshot = scheduler.Tick();
            foreach (int n in hdds)
            {
                bool on = disks.IsSpunUp(n);
                if (!spin.TryGetValue(n, out bool before) || before != on)
                    Print($"HDD {n}: {(on ? "spinning" : "ASLEEP")}");
                spin[n] = on;
            }
            if (clock.Elapsed >= nextReport)
            {
                foreach (MinimalRow row in MinimalView.Build(snapshot, AppSettings.Default with { MinimalRows = ["cpu", "gpu", "igpu", "ram", "fan", "ssd", "hdd", "net"] }))
                    Print($"{row.Label,-5}{string.Join("  ", row.Cells.Select(c => c.Text))}");
                Report(nextReport >= TimeSpan.FromMinutes(1));
                nextReport = clock.Elapsed + TimeSpan.FromMinutes(1);
            }
            Thread.Sleep(scheduler.NextDelay ?? TimeSpan.FromSeconds(1));
        }

        foreach (FullLine line in FullView.Build(snapshot, AppSettings.Default, 10000, 1, 0).Columns.SelectMany(c => c))
            Print(line.IsHeader ? $"== {line.Text}" : $"   {line.Text,-40} {line.Value!.Text}");
        Report(true);

        void Report(bool reads)
        {
            process.Refresh();
            double cpu = (process.TotalProcessorTime - cpuStart) / clock.Elapsed / Environment.ProcessorCount * 100;
            Print($"-- {clock.Elapsed.TotalSeconds:F0} s, CPU {cpu:F3}% of all cores, working set {process.WorkingSet64 / 1048576} MB");
            if (reads)
                Print("-- reads: " + string.Join(", ", source.Reads.Where(r => !r.Key.StartsWith("/nic")).Select(r => $"{r.Key.Split('/')[1]}{(r.Key.Length < 12 ? r.Key[(r.Key.LastIndexOf('/'))..] : "")}={r.Value}")));
        }
    }

    /// <summary>Only reports when HDDs fall asleep and wake up. Reads no sensors and needs no administrator rights.</summary>
    public static void Spin(int seconds)
    {
        var disks = new DiskActivity();
        Dictionary<int, (bool On, long Operations)> last = [];
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed.TotalSeconds < seconds)
        {
            foreach (int n in DiskActivity.HardDrives())
            {
                bool on = disks.IsSpunUp(n);
                long operations = disks.Sample(n) is { } s ? s.ReadCount + s.WriteCount : 0;
                if (!last.TryGetValue(n, out (bool On, long Operations) before) || before.On != on || before.Operations != operations)
                    Console.WriteLine($"{DateTime.Now:HH:mm:ss}  HDD {n}: {(on ? "spinning" : "ASLEEP")}, operations {operations} (+{operations - before.Operations})");
                last[n] = (on, operations);
            }
            Thread.Sleep(5000);
        }
    }

    private sealed class CountingSource(ISensorSource inner) : ISensorSource
    {
        public Dictionary<string, int> Reads { get; } = [];
        public IReadOnlyList<DeviceInfo> Devices => inner.Devices;
        public bool DriverAvailable => inner.DriverAvailable;
        public void Refresh() => inner.Refresh();
        public void Dispose() => inner.Dispose();

        public IReadOnlyList<SensorReading> Read(string deviceId)
        {
            Reads[deviceId] = Reads.GetValueOrDefault(deviceId) + 1;
            return inner.Read(deviceId);
        }
    }
}
