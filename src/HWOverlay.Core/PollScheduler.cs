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
                if (device.DriveNumber is not null)
                    next = Min(next, state.CounterDue);
            }
            return next > now ? next - now : TimeSpan.Zero;
        }
    }

    private TimeSpan Now => time.GetElapsedTime(_start);

    // A longer gap means a pause, and an average over it would be misleading.
    private TimeSpan MaxRateGap => Periods.Fast * 2 > MinRateGapLimit ? Periods.Fast * 2 : MinRateGapLimit;

    public Snapshot Tick()
    {
        source.Refresh();
        var result = new List<DeviceSnapshot>();
        bool driver = source.DriverAvailable;
        foreach (DeviceInfo device in Visible().ToList())
        {
            State state = StateOf(device);
            if (device.DriveNumber is { } drive && state.CounterDue <= Now)
                UpdateRates(device, drive, state);
            if (state.Due <= Now)
                Poll(device, state, driver);
            if (state.Failures == 0)
                result.Add(new DeviceSnapshot(device, [.. state.Readings, .. state.Rates], state.ReadAt, state.Stale));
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
            state.Readings = normalizer.Normalize(device, source.Read(device.Id), driver);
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
        return due + period > now ? due + period : now + period;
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
