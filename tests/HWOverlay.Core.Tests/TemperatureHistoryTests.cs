using HWOverlay.Core.Views;

namespace HWOverlay.Core.Tests;

public class TemperatureHistoryTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);
    private readonly TemperatureHistory _sut = new();

    private static DateTimeOffset At(double seconds) => T0.AddSeconds(seconds);

    [Fact]
    public void Points_older_than_sixty_seconds_are_dropped()
    {
        for (int i = 0; i <= 100; i++)
            _sut.Add(At(i), i);
        IReadOnlyList<(double AgeSeconds, float Value)> points = _sut.Points(At(100));
        Assert.Equal(61, points.Count);
        Assert.Equal((60, 40f), points[0]);
        Assert.Equal((0, 100f), points[^1]);
    }

    [Fact]
    public void Gap_over_five_seconds_clears_history()
    {
        _sut.Add(At(0), 50);
        _sut.Add(At(5), 51);
        Assert.Equal(2, _sut.Points(At(5)).Count);
        _sut.Add(At(10.5), 52);
        Assert.Equal(52f, Assert.Single(_sut.Points(At(10.5))).Value);
    }

    [Fact]
    public void Same_reading_is_added_once()
    {
        _sut.Add(At(0), 50);
        _sut.Add(At(0), 50);
        Assert.Single(_sut.Points(At(0)));
    }

    [Fact]
    public void Clock_set_back_clears_history()
    {
        _sut.Add(At(100), 50);
        _sut.Add(At(0), 51);
        Assert.Equal((0, 51f), Assert.Single(_sut.Points(At(0))));
    }
}
