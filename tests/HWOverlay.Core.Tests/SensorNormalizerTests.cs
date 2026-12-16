namespace HWOverlay.Core.Tests;

public class SensorNormalizerTests
{
    private static readonly DeviceInfo Cpu = new("/intelcpu/0", "CPU", DeviceKind.Cpu);
    private static readonly DeviceInfo Gpu = new("/gpu-nvidia/0", "GPU", DeviceKind.GpuDiscrete);
    private static readonly DeviceInfo Board = new("/motherboard", "Gigabyte Z790 UD AX", DeviceKind.Board);
    private static readonly DeviceInfo Ssd = new("/ssd/2", "SSD", DeviceKind.Storage, DriveNumber: 2);

    private readonly HashSet<string> _seen = [];
    private readonly SensorNormalizer _sut;

    public SensorNormalizerTests() => _sut = new SensorNormalizer(_seen);

    private IReadOnlyList<SensorReading> Run(DeviceInfo d, Quantity q, float value, int index = 0, bool driver = true)
        => _sut.Normalize(d, [new SensorReading($"{d.Id}/{q}/{index}", "raw", q, index, value)], driver);

    [Fact]
    public void Twelve_volt_rail_is_scaled_and_named()
    {
        SensorReading r = Assert.Single(Run(Board, Quantity.Voltage, 2.01f, 2));
        Assert.Equal("+12V", r.Name);
        Assert.Equal(12.06f, r.Value, 0.01f);
        Assert.True(r.Uncertain);
    }

    [Theory]
    [InlineData("Gigabyte Z790 UD")]          // the library already names and scales these
    [InlineData("ASUS ROG STRIX Z790-E GAMING WIFI")]
    public void Other_boards_are_left_as_the_library_gives_them(string board)
    {
        SensorReading r = Assert.Single(Run(Board with { Name = board }, Quantity.Voltage, 12.1f, 2));
        Assert.Equal(("raw", 12.1f, false), (r.Name, r.Value, r.Uncertain));
    }

    [Fact]
    public void Board_temperature_is_named_and_certain()
    {
        SensorReading r = Assert.Single(Run(Board, Quantity.Temperature, 32, 4));
        Assert.Equal(("VRM MOS", 32f, false), (r.Name, r.Value, r.Uncertain));
    }

    [Fact]
    public void Zero_temperature_is_dropped() => Assert.Empty(Run(Ssd, Quantity.Temperature, 0));

    [Fact]
    public void Zero_cpu_power_is_dropped() => Assert.Empty(Run(Cpu, Quantity.Power, 0));

    [Fact]
    public void Zero_load_is_kept() => Assert.Equal(0, Assert.Single(Run(Gpu, Quantity.Load, 0)).Value);

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void NaN_and_infinity_are_dropped(float value) => Assert.Empty(Run(Gpu, Quantity.Load, value));

    [Theory]
    [InlineData(Quantity.Temperature)]
    [InlineData(Quantity.Power)]
    [InlineData(Quantity.Voltage)]
    [InlineData(Quantity.Clock)]
    public void Without_driver_cpu_msr_values_are_dropped(Quantity q)
    {
        Assert.Empty(Run(Cpu, q, 50, driver: false));
        Assert.Single(Run(Cpu, q, 50, driver: true));
    }

    [Fact]
    public void Without_driver_cpu_load_is_kept_and_board_is_dropped()
    {
        Assert.Single(Run(Cpu, Quantity.Load, 18, driver: false));
        Assert.Empty(Run(Board, Quantity.Voltage, 2, driver: false));
    }

    [Fact]
    public void Fan_never_seen_spinning_is_hidden() => Assert.Empty(Run(Board, Quantity.Fan, 0, 3));

    [Fact]
    public void Fan_seen_before_is_shown_as_zero()
    {
        int seenEvents = 0;
        _sut.FanFirstSeen += _ => seenEvents++;

        Assert.Equal("CPU Fan", Assert.Single(Run(Board, Quantity.Fan, 1180)).Name);
        Run(Board, Quantity.Fan, 1190);
        Assert.Equal(0, Assert.Single(Run(Board, Quantity.Fan, 0)).Value);
        Assert.Equal(1, seenEvents);
    }

    [Fact]
    public void Gpu_fan_at_zero_is_kept() => Assert.Single(Run(Gpu, Quantity.Fan, 0));

    [Fact]
    public void Negative_level_is_clamped() => Assert.Equal(0, Assert.Single(Run(Ssd, Quantity.Level, -12)).Value);
}
