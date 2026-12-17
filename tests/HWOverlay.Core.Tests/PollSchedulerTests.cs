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
    public void Late_batch_uses_one_deadline_despite_different_read_times()
    {
        var gpu = Build.Gpu;
        _source.Devices = [Cpu, gpu];
        Show(Cpu, gpu);
        _time.Advance(TimeSpan.FromSeconds(10));
        _source.OnRead = _ => _time.Advance(TimeSpan.FromMilliseconds(100));
        _sut.Tick();
        Assert.Equal(TimeSpan.FromMilliseconds(800), _sut.NextDelay);
        _time.Advance(_sut.NextDelay!.Value);
        _sut.Tick();
        Assert.Equal(2, _source.Reads[Cpu.Id]);
        Assert.Equal(2, _source.Reads[gpu.Id]);
    }

    [Fact]
    public void Newly_visible_device_joins_existing_fast_schedule()
    {
        _source.Devices = [Cpu, Build.Gpu];
        Show(Cpu);
        _sut.Tick();
        _time.Advance(TimeSpan.FromMilliseconds(1250));
        Show(Cpu, Build.Gpu);
        _sut.Tick();
        _time.Advance(TimeSpan.FromMilliseconds(750));
        _sut.Tick();
        Assert.Equal(3, _source.Reads[Cpu.Id]);
        Assert.Equal(2, _source.Reads[Build.Gpu.Id]);
    }

    [Fact]
    public void Close_deadlines_are_combined_without_reading_early()
    {
        _sut.Periods = PollPeriods.Default with { Board = TimeSpan.FromMilliseconds(1040) };
        Show(Cpu, Board);
        _sut.Tick();
        Assert.Equal(TimeSpan.FromMilliseconds(1040), _sut.NextDelay);
        _time.Advance(_sut.NextDelay!.Value);
        _sut.Tick();
        Assert.Equal(2, _source.Reads[Board.Id]);
        Assert.Equal(2, _source.Reads[Cpu.Id]);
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

    [Fact]
    public void Cpu_only_does_not_request_storage()
    {
        _sut.Tick(new Demand(["cpu"], false));
        Assert.False(_source.StorageRequested);
    }

    [Fact]
    public void Temperature_only_reuses_snapshot_without_sampling_disk_counters()
    {
        var demand = new Demand(["ssd"], false);
        DeviceSnapshot before = Of(_sut.Tick(demand), Ssd);
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Same(before, Of(_sut.Tick(demand), Ssd));
        Assert.True(_source.StorageRequested);
        Assert.Equal(0, _disks.Samples);
        _time.Advance(TimeSpan.FromSeconds(59));
        Assert.NotSame(before, Of(_sut.Tick(demand), Ssd));
    }

    [Fact]
    public void Selecting_a_rate_samples_only_its_drive_and_deselecting_clears_it()
    {
        var demand = new Demand(["disks"], false) { Sensors = [Ssd.Id + "/rate/read"] };
        _disks.SpunUp = false;
        _sut.Tick(demand);
        _time.Advance(TimeSpan.FromSeconds(1));
        var sampled = Of(_sut.Tick(demand), Ssd);
        Assert.Contains(sampled.Readings, r => r.Id == Ssd.Id + "/rate/read");
        var temp = Of(_sut.Tick(new Demand(["disks"], false)), Ssd);
        Assert.DoesNotContain(temp.Readings, r => r.Id.Contains("/rate/"));
        Assert.Equal(2, _disks.Samples);
    }

    [Fact]
    public void Full_view_skips_hidden_rates_and_catalog_restores_them()
    {
        _source.Devices = [Ssd];
        var hidden = new HashSet<string> { Ssd.Id + "/rate/read", Ssd.Id + "/rate/write", Ssd.Id + "/rate/activity" };
        _sut.Tick(new Demand([], true) { Hidden = hidden });
        Assert.Equal(0, _disks.Samples);
        _sut.Tick(new Demand([], true));
        Assert.Equal(1, _disks.Samples);
    }

    [Fact]
    public void Reconnected_device_does_not_inherit_old_deadline()
    {
        var demand = new Demand(["ssd"], false);
        _sut.Tick(demand);
        _source.Devices = [];
        Assert.Empty(_sut.Tick(demand).Devices);
        _source.Devices = [Ssd];
        Assert.Single(_sut.Tick(demand).Devices);
        Assert.Equal(2, _source.Reads[Ssd.Id]);
    }

    [Fact]
    public void Catalog_and_full_view_never_reuse_partial_gpu_snapshot()
    {
        _source.Devices = [Build.Gpu];
        var compact = new Demand(["gpu"], false) { GpuSelection = _ => GpuMetrics.Load };
        var catalog = new Demand([], true);
        Assert.Equal("GPU Core", Assert.Single(Of(_sut.Tick(compact), Build.Gpu).Readings).Name);
        Assert.Equal("Temperature", Assert.Single(Of(_sut.Tick(catalog), Build.Gpu).Readings).Name);
        _sut.Tick(compact);
        _sut.Tick(compact with { Everything = true });
        Assert.Equal(2, _source.Reads[Build.Gpu.Id]);
        Assert.Equal([GpuMetrics.Load, GpuMetrics.Load], _source.Partial);
    }

    [Fact]
    public void Changing_selected_gpu_metrics_reads_immediately_but_same_selection_keeps_cadence()
    {
        _source.Devices = [Build.Gpu];
        var demand = new Demand(["gpu"], false) { GpuSelection = _ => GpuMetrics.Load };
        _sut.Tick(demand);
        _sut.Tick(demand with { });
        _sut.Tick(demand with { GpuSelection = _ => GpuMetrics.Power });
        _sut.Tick(demand with { GpuSelection = _ => GpuMetrics.AllSensors | GpuMetrics.Load });
        Assert.Equal([GpuMetrics.Load, GpuMetrics.Power], _source.Partial);
        Assert.Equal(1, _source.Reads[Build.Gpu.Id]);
    }

    private sealed class FakeSource : ISensorSource
    {
        public List<GpuMetrics> Partial { get; } = [];
        public IReadOnlyList<SensorReading> ReadGpu(string deviceId, GpuMetrics metrics)
        {
            Partial.Add(metrics);
            return [new SensorReading(deviceId + "/load/0", "GPU Core", Quantity.Load, 0, 40)];
        }

        public Dictionary<string, int> Reads { get; } = [];
        public HashSet<string> Failing { get; } = [];
        public Action<string>? OnRead { get; set; }
        public IReadOnlyList<DeviceInfo> Devices { get; set; } = [];
        public bool DriverAvailable => true;
        public bool StorageRequested { get; private set; }
        public void Refresh(bool needStorage) => StorageRequested = needStorage;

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

        public int Samples { get; private set; }
        public DiskSample? Sample(int driveNumber)
        {
            Samples++;
            return Get(driveNumber);
        }
        public bool IsSpunUp(int driveNumber) => SpunUp;
        private DiskSample Get(int drive) => _samples.GetValueOrDefault(drive) ?? new DiskSample(0, 0, 0, 0, 0, 0);
    }
}
