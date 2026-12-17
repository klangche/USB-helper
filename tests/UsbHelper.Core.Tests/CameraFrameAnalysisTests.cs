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

public class CameraPreviewTests
{
    [Fact]
    public void A_wide_picture_is_shrunk_by_taking_every_nth_pixel()
    {
        // 1920×1080 → step 4 → 480×270. Pixel (x, y) of the source holds the value x + y.
        var width = 1920;
        var height = 1080;
        var rowBytes = (width * 4) + 16;
        var source = new byte[rowBytes * height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                source[(y * rowBytes) + (x * 4)] = (byte)((x + y) % 251);
            }
        }
        var preview = CameraPreview.Shrink(source, width, height, rowBytes);
        Assert.Equal((480, 270), (preview.Width, preview.Height));
        Assert.Equal((4 + 8) % 251, preview.Bgra[((2 * 480) + 1) * 4]);
    }

    [Fact]
    public void A_small_picture_is_kept_whole()
    {
        var preview = CameraPreview.Shrink(new byte[640 * 4 * 2], 320, 2, 320 * 4);
        Assert.Equal((320, 2), (preview.Width, preview.Height));
    }

    // #922: native first and marked, then the standard 16:9 and 4:3 sizes the camera lists, biggest first.
    [Fact]
    public void Offered_sizes_are_native_then_the_standard_ones_the_camera_has()
    {
        var camera = new CameraDevice("cam", [new CameraMode(1552, 1552, 30), new CameraMode(1920, 1080, 30), new CameraMode(1760, 1328, 30),
            new CameraMode(1280, 720, 30), new CameraMode(640, 480, 30)]);
        Assert.Equal([(1552, 1552), (1920, 1080), (1280, 720), (640, 480)], camera.CommonModes.Select(mode => (mode.Width, mode.Height)));
        Assert.True(camera.CommonModes[0].IsNative);
        Assert.False(camera.CommonModes[1].IsNative);
        Assert.Single(new CameraDevice("odd", [new CameraMode(800, 600, 30)]).CommonModes);
        Assert.Empty(new CameraDevice("none", []).CommonModes);
    }

    // #922: the live meter reads only the last seconds.
    [Fact]
    public void The_live_rate_and_dropped_frames_cover_only_the_last_two_seconds()
    {
        var times = new List<double>();
        for (var i = 0; i < 90; i++)
        {
            times.Add(i / 30.0); // 30 fps, then a gap of three frames, then 30 fps again
        }
        times.AddRange(Enumerable.Range(0, 60).Select(i => 3 + (3.0 / 30) + (i / 30.0)));
        var live = CameraFrameAnalysis.Live(times);
        Assert.InRange(live.Fps, 29, 31);
        Assert.Equal(0, live.Dropped);
        Assert.Equal(new CameraLive(0, 0), CameraFrameAnalysis.Live([0, 1]));
    }

    // #922: the slowest and fastest rate between two frames.
    [Fact]
    public void Min_and_max_rates_come_from_the_longest_and_shortest_gap()
    {
        var measured = CameraFrameAnalysis.Analyze([0, 0.025, 0.05, 0.1, 0.125], 640, 480);
        Assert.Equal(20, measured.MinFps, 3);
        Assert.Equal(40, measured.MaxFps, 3);
    }
}
