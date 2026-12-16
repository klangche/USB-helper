using UsbHelper.Core.AvTest;

namespace UsbHelper.Core.Tests;

public class CameraFrameAnalysisTests
{
    private static double[] Steady(int count, double interval) => [.. Enumerable.Range(0, count).Select(i => i * interval)];

    [Fact]
    public void A_steady_30_fps_run_reads_30_and_drops_nothing()
    {
        var result = CameraFrameAnalysis.Analyze(Steady(91, 1.0 / 30), 1920, 1080);
        Assert.Equal(30, result.Fps, 1);
        Assert.Equal(0, result.Dropped);
        Assert.Equal(3, result.Seconds, 2);
        Assert.Equal((1920, 1080), (result.Width, result.Height));
    }

    [Fact]
    public void A_gap_of_three_intervals_is_two_dropped_frames()
    {
        var times = Steady(10, 0.1).Select((t, i) => i >= 5 ? t + 0.2 : t).ToArray();
        var result = CameraFrameAnalysis.Analyze(times, 640, 480);
        Assert.Equal(2, result.Dropped);
        Assert.Equal(300, result.WorstGapMs, 3);
    }

    [Fact]
    public void Fewer_than_two_frames_has_nothing_to_measure()
    {
        Assert.False(CameraFrameAnalysis.Analyze([0.5], 640, 480).HasFrames);
        Assert.False(CameraFrameAnalysis.Analyze([], 0, 0).HasFrames);
    }
}
