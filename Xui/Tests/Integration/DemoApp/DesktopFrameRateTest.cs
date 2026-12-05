using Xui.Apps.DemoApp.Desktop;

namespace Xui.Tests.Integration.DemoApp;

public class DesktopFrameRateTest
{
    [Theory]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(120)]
    [InlineData(144)]
    public void MeasuresNativeCadenceAndIgnoresDuplicateTimestamps(int rate)
    {
        var counter = new DesktopFrameRate();
        for (var i = 0; i <= rate * 2; i++)
        {
            var timestamp = TimeSpan.FromSeconds((double)i / rate);
            counter.Observe(timestamp);
            counter.Observe(timestamp); // Additional paint/notification in the same frame.
        }
        Assert.Equal(rate, counter.FramesPerSecond);
    }

    [Fact]
    public void MissedFramesReduceRateInsteadOfReportingTheRefreshBudget()
    {
        var counter = new DesktopFrameRate();
        counter.Observe(TimeSpan.Zero);
        // A 120 Hz display delivers only every other frame to the app.
        for (var i = 2; i <= 120; i += 2) counter.Observe(TimeSpan.FromSeconds(i / 120d));
        Assert.Equal(60, counter.FramesPerSecond);
    }

    [Fact]
    public void IdleAndClockResetStartAFreshSampleWindow()
    {
        var counter = new DesktopFrameRate();
        for (var i = 0; i <= 60; i++) counter.Observe(TimeSpan.FromSeconds(i / 60d));
        Assert.Equal(60, counter.FramesPerSecond);
        counter.Observe(TimeSpan.FromSeconds(10));
        Assert.Null(counter.FramesPerSecond);
        for (var i = 1; i <= 120; i++) counter.Observe(TimeSpan.FromSeconds(10 + i / 120d));
        Assert.Equal(120, counter.FramesPerSecond);
        counter.Observe(TimeSpan.Zero);
        Assert.Null(counter.FramesPerSecond);
    }
}
