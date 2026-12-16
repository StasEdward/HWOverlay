using System.Collections.Concurrent;

namespace HWOverlay.Core.Tests;

public sealed class PollLoopTests : IDisposable
{
    private static readonly PollPeriods Quick = new(TimeSpan.FromMilliseconds(20), TimeSpan.FromMilliseconds(20), TimeSpan.FromSeconds(10));

    private readonly FlakySource _source = new();
    private readonly BlockingCollection<Snapshot> _snapshots = [];
    private readonly ConcurrentQueue<Exception> _faults = new();
    private readonly PollLoop _sut;

    public PollLoopTests()
    {
        _sut = new PollLoop(() => _source, new NoDisks(), new SensorNormalizer(new HashSet<string>())) { RetryDelay = TimeSpan.FromMilliseconds(20) };
        _sut.Updated += (s, _) => _snapshots.Add(s);
        _sut.Faulted += _faults.Enqueue;
    }

    public void Dispose() => _sut.Dispose();

    private Snapshot? Next(Func<Snapshot, bool> match)
    {
        DateTime end = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < end)
        {
            if (_snapshots.TryTake(out Snapshot? s, 200) && match(s))
                return s;
        }
        return null;
    }

    [Fact]
    public void Polling_survives_an_error_outside_a_device_read()
    {
        _sut.Configure(new Demand(["cpu"], false), Quick);
        _sut.Start();
        Assert.NotNull(Next(s => s.Devices.Count == 1));

        _source.Broken = true;
        Assert.NotNull(Next(s => s.Devices.Count == 0));   // old values must not look live
        Assert.NotEmpty(_faults);

        _source.Broken = false;
        Assert.NotNull(Next(s => s.Devices.Count == 1));
    }

    [Fact]
    public void Snapshot_says_which_demand_it_answers()
    {
        var first = new Demand(["cpu"], false);
        var second = new Demand([], true);
        var seen = new BlockingCollection<Demand>();
        _sut.Updated += (_, d) => seen.Add(d);
        _sut.Configure(first, Quick);
        _sut.Start();
        Assert.True(seen.TryTake(out Demand? d1, 5000));
        Assert.Same(first, d1);
        _sut.Configure(second, Quick);
        DateTime end = DateTime.UtcNow.AddSeconds(5);
        while (seen.TryTake(out d1, 1000) && d1 != second)
            Assert.True(DateTime.UtcNow < end);
        Assert.Same(second, d1);
    }

    [Fact]
    public void Failure_to_open_is_reported()
    {
        using var failed = new ManualResetEventSlim();
        using var sut = new PollLoop(() => throw new InvalidOperationException("no hardware"), new NoDisks(),
            new SensorNormalizer(new HashSet<string>()));
        sut.OpenFailed += _ => failed.Set();
        sut.Start();
        Assert.True(failed.Wait(5000));
    }

    private sealed class FlakySource : ISensorSource
    {
        public volatile bool Broken;
        public IReadOnlyList<DeviceInfo> Devices { get; } = [Build.Cpu];
        public bool DriverAvailable => true;

        public void Refresh()
        {
            if (Broken)
                throw new InvalidOperationException("Collection was modified");
        }

        public IReadOnlyList<SensorReading> Read(string deviceId) => [new("t", "CPU Package", Quantity.Temperature, 0, 50)];
        public void Dispose() { }
    }

    private sealed class NoDisks : IDiskActivity
    {
        public DiskSample? Sample(int driveNumber) => null;
        public bool IsSpunUp(int driveNumber) => false;
    }
}
