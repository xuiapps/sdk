namespace Xui.Apps.DemoApp.Desktop;

/// <summary>Measures delivered native frame cadence, independently of CPU render duration.</summary>
public sealed class DesktopFrameRate
{
    private TimeSpan? previous;
    private TimeSpan windowStart;
    private int intervals;
    public int? FramesPerSecond { get; private set; }

    /// <summary>Samples unique frame timestamps. Duplicate paints cannot inflate the rate.</summary>
    public bool Observe(TimeSpan timestamp)
    {
        if (previous == timestamp) return false;
        if (previous is not { } last || timestamp < last || timestamp - last > TimeSpan.FromSeconds(1))
        {
            previous = windowStart = timestamp;
            intervals = 0;
            var changed = FramesPerSecond.HasValue;
            FramesPerSecond = null;
            return changed;
        }
        previous = timestamp;
        intervals++;
        var elapsed = timestamp - windowStart;
        if (elapsed < TimeSpan.FromMilliseconds(500)) return false;
        var rate = (int)Math.Round(intervals / elapsed.TotalSeconds);
        windowStart = timestamp;
        intervals = 0;
        if (FramesPerSecond == rate) return false;
        FramesPerSecond = rate;
        return true;
    }
}
