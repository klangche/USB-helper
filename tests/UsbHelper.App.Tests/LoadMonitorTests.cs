using UsbHelper.App;
using Xunit;

namespace UsbHelper.App.Tests;

[Collection("MotionPolicy")]
public class LoadMonitorTests
{
    // A tick every `step` ms, from `start`, for `count` ticks; returns the time after the last one.
    private static long Run(long start, int step, int count)
    {
        var now = start;
        for (var i = 0; i < count; i++)
        {
            now += step;
            LoadMonitor.Tick(now);
        }
        return now;
    }

    [Fact]
    public void A_machine_that_keeps_up_never_gets_the_lighter_mode()
    {
        LoadMonitor.Reset(0);
        Run(0, 200, 400);
        Assert.False(MotionPolicy.Lighter);
    }

    [Fact]
    public void Start_up_lateness_is_ignored()
    {
        LoadMonitor.Reset(0);
        Run(0, 500, 40);
        Assert.False(MotionPolicy.Lighter);
    }

    [Fact]
    public void A_slow_machine_gets_the_lighter_mode_and_loses_it_when_calm_again()
    {
        LoadMonitor.Reset(0);
        var now = Run(0, 200, 50);
        now = Run(now, 500, 40);
        Assert.True(MotionPolicy.Lighter);
        Assert.True(MotionPolicy.Reduced);
        Run(now, 200, 150);
        Assert.False(MotionPolicy.Lighter);
    }
}
