using HWOverlay.Core.Views;

namespace HWOverlay.Core;

public record PollPeriods(TimeSpan Fast, TimeSpan Board, TimeSpan Storage)
{
    public static PollPeriods Default { get; } = new(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(60));
}

/// <summary>Decides which device is read and when. Not thread-safe: owned by the poll thread.</summary>
public class PollScheduler(ISensorSource source, IDiskActivity disks, SensorNormalizer normalizer, TimeProvider time)
{
    private static readonly TimeSpan FirstBackoff = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan MaxBackoff = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan MinRateGapLimit = TimeSpan.FromSeconds(5);

    private readonly Dictionary<string, State> _states = [];
    private DeviceInfo[] _devices = [];
    private Demand? _demand;
    private readonly HashSet<string> _rateDevices = [];
    private TimeSpan _tickStart;
    private readonly long _start = time.GetTimestamp();

    public event Action<string, Exception>? DeviceFailed;

    public PollPeriods Periods { get; set; } = PollPeriods.Default;

    /// <summary>Ids of devices some view needs. Empty pauses polling.</summary>
    public IReadOnlySet<string> VisibleDevices { get; set; } = new HashSet<string>();

    /// <summary>Time until the next poll, or null to sleep until visibility changes.</summary>
    public TimeSpan? NextDelay
    {
        get
        {
            if (VisibleDevices.Count == 0)
                return null;

            TimeSpan now = Now;
            TimeSpan next = now + Periods.Fast;   // also re-checks for devices that are attached later
            foreach (DeviceInfo device in Visible())
            {
                State state = StateOf(device);
                next = Min(next, state.Due);
                if (NeedsRates(device))
                    next = Min(next, state.CounterDue);
            }
            // Defer nearby deadlines to one wake-up, without reading a device early.
            TimeSpan limit = next + Min(Periods.Fast / 10, TimeSpan.FromMilliseconds(60));
            foreach (DeviceInfo device in Visible())
            {
                State state = StateOf(device);
                if (state.Due > next && state.Due <= limit)
                    next = state.Due;
                if (NeedsRates(device) && state.CounterDue > next && state.CounterDue <= limit)
                    next = state.CounterDue;
            }
            return next > now ? next - now : TimeSpan.Zero;
        }
    }

    private TimeSpan Now => time.GetElapsedTime(_start);

    // A longer gap means a pause, and an average over it would be misleading.
    private TimeSpan MaxRateGap => Periods.Fast * 2 > MinRateGapLimit ? Periods.Fast * 2 : MinRateGapLimit;

    private bool NeedsRates(DeviceInfo device) =>
        device.DriveNumber is not null && (_demand is null || _rateDevices.Contains(device.Id));

    private void Refresh(Demand? demand)
    {
        bool storage = demand is null || demand.Everything ||
            demand.Items.Any(i => i.Equals("disks", StringComparison.OrdinalIgnoreCase) ||
                i.Equals("ssd", StringComparison.OrdinalIgnoreCase) || i.Equals("hdd", StringComparison.OrdinalIgnoreCase));
        source.Refresh(storage);
        var devices = source.Devices;
        bool changed = !_devices.SequenceEqual(devices);
        if (!changed && ReferenceEquals(demand, _demand))
            return;

        if (changed)
        {
            foreach (DeviceInfo old in _devices)
                if (!devices.Contains(old))
                    _states.Remove(old.Id);
            _devices = [.. devices];
        }

        _demand = demand;
        _rateDevices.Clear();
        if (demand is null)
            return; // Probe sets VisibleDevices directly.

        HashSet<string> visible = [.. KeyMetrics.RequiredDevices(devices, demand.Items, demand.Sensors)];
        foreach (DeviceInfo device in devices)
        {
            string id = device.Id;
            bool full = demand.Everything && !demand.Hidden.Contains(id);
            if (full)
                visible.Add(id);
            if (device.Kind == DeviceKind.GpuDiscrete && visible.Contains(id))
            {
                State gpu = StateOf(device);
                GpuMetrics metrics = full ? GpuMetrics.AllSensors : demand.GpuSelection?.Invoke(device) ?? GpuMetrics.AllSensors;
                // Never reuse a partial reading for the settings catalog or a newly enabled sensor.
                if (gpu.Metrics != metrics && gpu.Failures == 0)
                    gpu.Due = TimeSpan.Zero;
                gpu.Metrics = metrics;
            }
            if (device.DriveNumber is null)
                continue;

            bool showRates = full && !(demand.Hidden.Contains(id + "/rate/read") &&
                demand.Hidden.Contains(id + "/rate/write") && demand.Hidden.Contains(id + "/rate/activity"));
            if (showRates || demand.Sensors.Any(s => s.StartsWith(id + "/rate/", StringComparison.Ordinal)))
                _rateDevices.Add(id);
            else if (_states.TryGetValue(id, out State? state))
            {
                state.Sample = null;
                state.CounterDue = TimeSpan.Zero;
                state.Rates = [];
                state.Cached = null;
            }
        }
        VisibleDevices = visible;
    }

    public Snapshot Tick(Demand? demand = null)
    {
        Refresh(demand);
        _tickStart = Now;
        var result = new List<DeviceSnapshot>();
        bool driver = source.DriverAvailable;
        foreach (DeviceInfo device in Visible())
        {
            State state = StateOf(device);
            if (device.DriveNumber is { } drive && NeedsRates(device) && state.CounterDue <= Now)
            {
                UpdateRates(device, drive, state);
                state.Cached = null;
            }
            if (state.Due <= Now)
            {
                Poll(device, state, driver);
                state.Cached = null;
            }
            if (state.Failures == 0)
                result.Add(state.Cached ??= new DeviceSnapshot(device,
                    state.Rates.Count == 0 ? state.Readings : [.. state.Readings, .. state.Rates], state.ReadAt, state.Stale));
        }
        return new Snapshot(result, driver);
    }

    private void Poll(DeviceInfo device, State state, bool driver)
    {
        TimeSpan period = PeriodOf(device);
        if (device is { IsHdd: true, DriveNumber: { } drive } && !ShouldReadHdd(drive, state))
        {
            state.Stale = true;
            state.Due = NextDue(state.Due, period);
            return;
        }

        try
        {
            var readings = _demand is not null && device.Kind == DeviceKind.GpuDiscrete &&
                state.Metrics != GpuMetrics.None && !state.Metrics.HasFlag(GpuMetrics.AllSensors)
                ? source.ReadGpu(device.Id, state.Metrics)
                : source.Read(device.Id);
            state.Readings = normalizer.Normalize(device, readings, driver);
            state.ReadAt = time.GetUtcNow();
            state.Stale = false;
            state.Failures = 0;
            state.Due = NextDue(state.Due, period);
            // Taken after the read, so our own access does not look like activity next time.
            if (device is { IsHdd: true, DriveNumber: { } d })
                state.OperationsAtRead = Operations(disks.Sample(d));
        }
        catch (Exception e)
        {
            double factor = Math.Pow(2, Math.Min(state.Failures, 10));
            state.Failures++;
            state.Due = Now + Min(FirstBackoff * factor, MaxBackoff);
            DeviceFailed?.Invoke(device.Id, e);
        }
    }

    private bool ShouldReadHdd(int drive, State state)
    {
        if (!disks.IsSpunUp(drive))
            return false;
        return state.OperationsAtRead is not { } before || (Operations(disks.Sample(drive)) is { } now && now != before);
    }

    private static long? Operations(DiskSample? s) => s is null ? null : s.ReadCount + s.WriteCount;

    private void UpdateRates(DeviceInfo device, int drive, State state)
    {
        TimeSpan now = Now;
        DiskSample? sample = disks.Sample(drive);
        TimeSpan gap = now - state.SampleAt;
        if (sample is not null && state.Sample is { } previous && gap > TimeSpan.Zero && gap <= MaxRateGap)
        {
            double seconds = gap.TotalSeconds;
            long queryTime = sample.QueryTime - previous.QueryTime;
            double idle = queryTime > 0 ? (double)(sample.IdleTime - previous.IdleTime) / queryTime : 1;
            state.Rates =
            [
                new($"{device.Id}/rate/read", "Read Rate", Quantity.Throughput, 0, (float)(Math.Max(0, sample.BytesRead - previous.BytesRead) / seconds)),
                new($"{device.Id}/rate/write", "Write Rate", Quantity.Throughput, 1, (float)(Math.Max(0, sample.BytesWritten - previous.BytesWritten) / seconds)),
                new($"{device.Id}/rate/activity", "Activity", Quantity.Load, 0, (float)(100 * Math.Clamp(1 - idle, 0, 1))),
            ];
        }
        else
        {
            state.Rates = [];
        }
        state.Sample = sample;
        state.SampleAt = now;
        state.CounterDue = NextDue(state.CounterDue, Periods.Fast);
    }

    private TimeSpan PeriodOf(DeviceInfo device) => device.Kind switch
    {
        DeviceKind.Board => Periods.Board,
        DeviceKind.Storage => Periods.Storage,
        _ => Periods.Fast,
    };

    /// <summary>Keeps the cadence, but skips missed polls instead of catching up.</summary>
    private TimeSpan NextDue(TimeSpan due, TimeSpan period)
    {
        TimeSpan now = Now;
        // A late poll (or a newly visible device) must not create a separate
        // timer for every read completion. Use one deadline for the whole batch.
        if (due + period > now)
            return due + period;
        TimeSpan next = _tickStart + period;
        if (period == Periods.Fast)
        {
            // Join the existing fast cadence after switching panels. Avoid a second
            // read immediately after the first if the next boundary is very close.
            next -= TimeSpan.FromTicks(_tickStart.Ticks % period.Ticks);
            if (next - _tickStart < period / 2)
                next += period;
        }
        return next > now ? next : now + period;
    }

    private IEnumerable<DeviceInfo> Visible() => source.Devices.Where(d => VisibleDevices.Contains(d.Id));

    private State StateOf(DeviceInfo device)
    {
        if (!_states.TryGetValue(device.Id, out State? state))
            _states[device.Id] = state = new State();
        return state;
    }

    private static TimeSpan Min(TimeSpan a, TimeSpan b) => a < b ? a : b;

    private sealed class State
    {
        public GpuMetrics Metrics = GpuMetrics.AllSensors;
        public DeviceSnapshot? Cached;
        public IReadOnlyList<SensorReading> Readings = [];
        public IReadOnlyList<SensorReading> Rates = [];
        public DateTimeOffset ReadAt;
        public bool Stale;
        public int Failures;
        public TimeSpan Due;
        public TimeSpan CounterDue;
        public long? OperationsAtRead;
        public DiskSample? Sample;
        public TimeSpan SampleAt;
    }
}
