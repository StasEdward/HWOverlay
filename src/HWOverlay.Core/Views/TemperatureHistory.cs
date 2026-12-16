namespace HWOverlay.Core.Views;

/// <summary>Values of the last minute. A pause (sleep, lock) clears it, so the graph never joins points across a gap.</summary>
public class TemperatureHistory
{
    public const double WindowSeconds = 60;
    private static readonly TimeSpan MinGapLimit = TimeSpan.FromSeconds(5);

    private readonly Queue<(DateTimeOffset At, float Value)> _points = new();
    private DateTimeOffset _last;

    /// <param name="period">Expected time between values; a gap over twice as long counts as a pause.</param>
    public void Add(DateTimeOffset at, float value, TimeSpan period = default)
    {
        TimeSpan maxGap = period * 2 > MinGapLimit ? period * 2 : MinGapLimit;
        if (_points.Count > 0)
        {
            if (at == _last)
                return;
            if (at < _last || at - _last > maxGap)
                _points.Clear();
        }
        _points.Enqueue((at, value));
        _last = at;
        while ((at - _points.Peek().At).TotalSeconds > WindowSeconds)
            _points.Dequeue();
    }

    public IReadOnlyList<(double AgeSeconds, float Value)> Points(DateTimeOffset now)
        => [.. _points.Select(p => ((now - p.At).TotalSeconds, p.Value)).Where(p => p.TotalSeconds <= WindowSeconds)];
}
