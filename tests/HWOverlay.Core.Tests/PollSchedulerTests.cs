using Microsoft.Extensions.Time.Testing;

namespace HWOverlay.Core.Tests;

public class PollSchedulerTests
{
    private static readonly DeviceInfo Cpu = new("cpu", "CPU", DeviceKind.Cpu);
    private static readonly DeviceInfo Board = new("board", "Board", DeviceKind.Board);
    private static readonly DeviceInfo Hdd = new("/hdd/0", "HDD", DeviceKind.Storage, IsHdd: true, DriveNumber: 0);
    private static readonly DeviceInfo Ssd = new("/ssd/2", "SSD", DeviceKind.Storage, DriveNumber: 2);

    private readonly FakeSource _source = new();
    private readonly FakeDisks _disks = new();
    private readonly FakeTimeProvider _time = new();
    private readonly PollScheduler _sut;

    public PollSchedulerTests()
    {
        _source.Devices = [Cpu, Board, Hdd, Ssd];
        _sut = new PollScheduler(_source, _disks, new SensorNormalizer(new HashSet<string>()), _time);
    }

    private void Show(params DeviceInfo[] devices) => _sut.VisibleDevices = devices.Select(d => d.Id).ToHashSet();

    private Snapshot RunSeconds(int seconds, Action? eachSecond = null)
    {
        Snapshot last = _sut.Tick();
        for (int i = 0; i < seconds; i++)
        {
            _time.Advance(TimeSpan.FromSeconds(1));
            eachSecond?.Invoke();
            last = _sut.Tick();
        }
        return last;
    }

    private static DeviceSnapshot Of(Snapshot s, DeviceInfo d) => s.Devices.Single(x => x.Device.Id == d.Id);

    [Fact]
    public void Cpu_is_read_every_second_board_every_three()
    {
        Show(Cpu, Board);
        RunSeconds(6);
        Assert.Equal(1 + 6, _source.Reads[Cpu.Id]);
        Assert.Equal(1 + 2, _source.Reads[Board.Id]);
    }

    [Fact]
    public void Hidden_device_is_never_read()
    {
        Show(Cpu);
        Snapshot s = RunSeconds(10);
        Assert.False(_source.Reads.ContainsKey(Board.Id));
        Assert.Equal(Cpu.Id, Assert.Single(s.Devices).Device.Id);
    }

    [Fact]
    public void Nothing_visible_means_no_reads_and_null_delay()
    {
        RunSeconds(10);
        Assert.Empty(_source.Reads);
        Assert.Null(_sut.NextDelay);
    }

    [Fact]
    public void Next_delay_is_the_time_to_the_nearest_poll()
    {
        Show(Cpu, Board);
        _sut.Tick();
        _time.Advance(TimeSpan.FromMilliseconds(400));
        Assert.Equal(TimeSpan.FromMilliseconds(600), _sut.NextDelay);
    }

    [Fact]
    public void Late_tick_does_not_cause_a_burst()
    {
        Show(Cpu);
        _sut.Tick();
        _time.Advance(TimeSpan.FromSeconds(10));
        _sut.Tick();
        _sut.Tick();
        Assert.Equal(2, _source.Reads[Cpu.Id]);
    }

    [Fact]
    public void Idle_hdd_is_not_read_and_is_stale()
    {
        Show(Hdd);
        Snapshot s = RunSeconds(600);
        Assert.Equal(1, _source.Reads[Hdd.Id]);
        Assert.True(Of(s, Hdd).Stale);
        Assert.Contains(Of(s, Hdd).Readings, r => r.Quantity == Quantity.Temperature);
    }

    [Fact]
    public void Active_hdd_is_read_after_sixty_seconds()
    {
        Show(Hdd);
        Snapshot s = RunSeconds(60, () => _disks.Add(0, readBytes: 4096));
        Assert.Equal(2, _source.Reads[Hdd.Id]);
        Assert.False(Of(s, Hdd).Stale);
    }

    [Fact]
    public void Our_own_hdd_read_does_not_count_as_activity()
    {
        Show(Hdd);
        _source.OnRead = id => { if (id == Hdd.Id) _disks.Add(0, readBytes: 512); };
        RunSeconds(600);
        Assert.Equal(1, _source.Reads[Hdd.Id]);
    }

    [Fact]
    public void Spun_down_hdd_is_not_read_even_if_counters_changed()
    {
        Show(Hdd);
        _sut.Tick();
        _disks.SpunUp = false;
        RunSeconds(120, () => _disks.Add(0, readBytes: 4096));
        Assert.Equal(1, _source.Reads[Hdd.Id]);
    }

    [Fact]
    public void Hdd_asleep_at_start_is_not_read_until_it_spins()
    {
        _disks.SpunUp = false;
        Show(Hdd);
        RunSeconds(120);
        Assert.False(_source.Reads.ContainsKey(Hdd.Id));
        _disks.SpunUp = true;
        RunSeconds(60);
        Assert.Equal(1, _source.Reads[Hdd.Id]);
    }

    [Fact]
    public void Ssd_is_read_every_sixty_seconds_regardless_of_activity()
    {
        Show(Ssd);
        RunSeconds(180);
        Assert.Equal(1 + 3, _source.Reads[Ssd.Id]);
    }

    [Fact]
    public void Throughput_comes_from_counter_difference()
    {
        Show(Ssd);
        Snapshot first = _sut.Tick();
        Assert.DoesNotContain(Of(first, Ssd).Readings, r => r.Quantity == Quantity.Throughput);

        Snapshot s = RunSeconds(1, () => _disks.Add(2, readBytes: 10_485_760, idleShare: 0.75));
        Assert.Equal(10_485_760, Of(s, Ssd).Readings.Single(r => r.Name == "Read Rate").Value);
        Assert.Equal(0, Of(s, Ssd).Readings.Single(r => r.Name == "Write Rate").Value);
        Assert.Equal(25, Of(s, Ssd).Readings.Single(r => r.Name == "Activity").Value, 0.1);
    }

    [Fact]
    public void Throughput_survives_a_slow_user_period()
    {
        _sut.Periods = PollPeriods.Default with { Fast = TimeSpan.FromSeconds(10) };
        Show(Ssd);
        Snapshot s = RunSeconds(10, () => _disks.Add(2, readBytes: 1000));
        Assert.Equal(1000, Of(s, Ssd).Readings.Single(r => r.Name == "Read Rate").Value);
    }

    [Fact]
    public void Failing_device_backs_off_and_others_continue()
    {
        Show(Cpu, Board);
        _source.Failing.Add(Board.Id);
        var failures = new List<string>();
        _sut.DeviceFailed += (id, _) => failures.Add(id);

        Snapshot s = RunSeconds(34);                       // attempts at 0, 5, 15; the next is at 35
        Assert.Equal(3, _source.Reads[Board.Id]);
        Assert.Equal(35, _source.Reads[Cpu.Id]);
        Assert.Equal(3, failures.Count);
        Assert.DoesNotContain(s.Devices, d => d.Device.Id == Board.Id);
    }

    [Fact]
    public void Backoff_is_capped_at_five_minutes()
    {
        Show(Board);
        _source.Failing.Add(Board.Id);
        RunSeconds(3600);                                  // 0,5,15,35,75,155,315 then every 300 s
        int before = _source.Reads[Board.Id];
        RunSeconds(600);
        Assert.Equal(before + 2, _source.Reads[Board.Id]);
    }

    [Fact]
    public void Success_resets_backoff()
    {
        Show(Board);
        _source.Failing.Add(Board.Id);
        RunSeconds(5);                                     // two failures, next attempt 10 s later
        _source.Failing.Clear();
        RunSeconds(10);
        int afterRecovery = _source.Reads[Board.Id];
        RunSeconds(3);
        Assert.Equal(afterRecovery + 1, _source.Reads[Board.Id]);
    }

    private sealed class FakeSource : ISensorSource
    {
        public Dictionary<string, int> Reads { get; } = [];
        public HashSet<string> Failing { get; } = [];
        public Action<string>? OnRead { get; set; }
        public IReadOnlyList<DeviceInfo> Devices { get; set; } = [];
        public bool DriverAvailable => true;

        public IReadOnlyList<SensorReading> Read(string deviceId)
        {
            Reads[deviceId] = Reads.GetValueOrDefault(deviceId) + 1;
            OnRead?.Invoke(deviceId);
            if (Failing.Contains(deviceId))
                throw new InvalidOperationException("boom");
            return [new SensorReading(deviceId + "/t", "Temperature", Quantity.Temperature, 0, 40)];
        }

        public void Dispose() { }
    }

    private sealed class FakeDisks : IDiskActivity
    {
        private readonly Dictionary<int, DiskSample> _samples = [];
        public bool SpunUp { get; set; } = true;

        public void Add(int drive, long readBytes, double idleShare = 1)
        {
            DiskSample s = Get(drive);
            _samples[drive] = s with
            {
                BytesRead = s.BytesRead + readBytes,
                ReadCount = s.ReadCount + 1,
                IdleTime = s.IdleTime + (long)(idleShare * 10_000_000),
                QueryTime = s.QueryTime + 10_000_000,
            };
        }

        public DiskSample? Sample(int driveNumber) => Get(driveNumber);
        public bool IsSpunUp(int driveNumber) => SpunUp;
        private DiskSample Get(int drive) => _samples.GetValueOrDefault(drive) ?? new DiskSample(0, 0, 0, 0, 0, 0);
    }
}
