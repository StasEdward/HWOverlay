namespace HWOverlay.Core;

/// <param name="Items">Rows the visible views show, as named in the settings.</param>
/// <param name="Everything">The full view is visible.</param>
public sealed record Demand(IReadOnlyList<string> Items, bool Everything)
{
    public static Demand Nothing { get; } = new([], false);

    /// <summary>Single sensors chosen in the visible views.</summary>
    public IReadOnlyList<string> Sensors { get; init; } = [];

    /// <summary>Devices the full view does not show.</summary>
    public IReadOnlySet<string> Hidden { get; init; } = new HashSet<string>();

    /// <summary>Resolved on the polling thread when devices or visible panels change.</summary>
    public Func<DeviceInfo, GpuMetrics>? GpuSelection { get; init; }

    public bool IsEmpty => !Everything && Items.Count == 0;
}

/// <summary>Reads sensors on its own thread, so a slow device never freezes the windows.</summary>
public sealed class PollLoop : IDisposable
{
    private const int FailuresToBlank = 3;
    private static readonly TimeSpan Recheck = TimeSpan.FromSeconds(5);

    private readonly Func<ISensorSource> _open;
    private readonly IDiskActivity _disks;
    private readonly SensorNormalizer _normalizer;
    private readonly AutoResetEvent _wake = new(false);
    private readonly Thread _thread;
    private volatile Demand _demand = Demand.Nothing;
    private volatile PollPeriods _periods = PollPeriods.Default;
    private volatile bool _stop;
    private bool _finished;

    public PollLoop(Func<ISensorSource> open, IDiskActivity disks, SensorNormalizer normalizer)
    {
        (_open, _disks, _normalizer) = (open, disks, normalizer);
        _thread = new Thread(Run) { IsBackground = true, Name = "Sensors" };
    }

    // All events are raised on the poll thread.
    /// <summary>New values and the demand they answer.</summary>
    public event Action<Snapshot, Demand>? Updated;
    public event Action<string, Exception>? DeviceFailed;
    public event Action<Exception>? OpenFailed;

    /// <summary>An error outside a device read. Polling goes on.</summary>
    public event Action<Exception>? Faulted;

    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(1);

    public void Start() => _thread.Start();

    public void Configure(Demand demand, PollPeriods periods)
    {
        lock (_wake)
        {
            if (_stop || _finished)
                return;
            _demand = demand;
            _periods = periods;
            _wake.Set();
        }
    }

    public void Dispose()
    {
        lock (_wake)
        {
            if (_stop || _finished)
                return;
            _stop = true;
            _wake.Set();
            if (!_thread.IsAlive)
                _wake.Dispose();
        }
        if (_thread.IsAlive && Thread.CurrentThread != _thread)
            _thread.Join(TimeSpan.FromSeconds(5));
    }

    private void Run()
    {
        try
        {
            using ISensorSource source = _open();
            var scheduler = new PollScheduler(source, _disks, _normalizer, TimeProvider.System);
            scheduler.DeviceFailed += (id, e) => DeviceFailed?.Invoke(id, e);
            int failures = 0;
            while (!_stop)
            {
                Demand demand = _demand;
                if (demand.IsEmpty)
                {
                    _wake.WaitOne();
                    continue;
                }
                try
                {
                    scheduler.Periods = _periods;
                    Snapshot snapshot = scheduler.Tick(demand);
                    Updated?.Invoke(snapshot, demand);
                    failures = 0;
                    // WaitOne truncates fractional milliseconds. Round up to avoid polling before the deadline.
                    TimeSpan delay = scheduler.NextDelay ?? Recheck;
                    _wake.WaitOne((int)Math.Ceiling(delay.TotalMilliseconds));
                }
                catch (Exception e)
                {
                    Faulted?.Invoke(e);
                    if (++failures == FailuresToBlank)
                        Updated?.Invoke(new Snapshot([], source.DriverAvailable), demand);   // old values must not look live
                    _wake.WaitOne(RetryDelay);
                }
            }
        }
        catch (Exception e)
        {
            OpenFailed?.Invoke(e);
        }
        finally
        {
            // The device read may outlive Dispose's join timeout.
            lock (_wake)
            {
                _finished = true;
                _wake.Dispose();
            }
        }
    }
}
