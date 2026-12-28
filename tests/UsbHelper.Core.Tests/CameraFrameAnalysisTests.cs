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
    public void Uneven_timestamps_with_every_frame_there_drop_nothing()
    {
        // 60 fps stamped alternately 11 and 22 ms apart, and now and then one a whole frame late.
        var times = Enumerable.Range(0, 1200).Select(i => (i / 60.0) - (i % 2 == 0 ? 0 : 0.0057)).ToArray();
        for (var i = 50; i < times.Length; i += 100)
        {
            times[i] += 0.014;
        }
        var result = CameraFrameAnalysis.Analyze(times, 640, 480);
        Assert.Equal(60, result.Fps, 0);
        Assert.Equal(0, result.Dropped);
    }

    [Fact]
    public void Lost_frames_are_counted_one_by_one()
    {
        var times = Steady(600, 1.0 / 30).Where((_, i) => i % 50 != 25).ToArray();
        Assert.Equal(12, CameraFrameAnalysis.Analyze(times, 640, 480).Dropped);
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

    // #1381: only the sizes the camera itself reports, from 720p up, biggest first, the biggest marked native.
    [Fact]
    public void Offered_sizes_are_the_cameras_own_from_720p_up()
    {
        var camera = new CameraDevice("cam", [new CameraMode(640, 480, 30), new CameraMode(1552, 1552, 30), new CameraMode(1920, 1080, 30),
            new CameraMode(1760, 1328, 30), new CameraMode(1280, 720, 30), new CameraMode(848, 480, 30)]);
        Assert.Equal([(1552, 1552), (1760, 1328), (1920, 1080), (1280, 720)], camera.CommonModes.Select(mode => (mode.Width, mode.Height)));
        Assert.True(camera.CommonModes[0].IsNative);
        Assert.False(camera.CommonModes[1].IsNative);
        Assert.False(camera.TooLow);
    }

    // 60 with 30, or 50 with 25, by the camera's fastest rate; never both families.
    [Theory]
    [InlineData(new[] { 60.0, 50, 30, 25 }, new[] { 60.0, 30 })]
    [InlineData(new[] { 59.94, 29.97, 25 }, new[] { 59.94, 29.97 })]
    [InlineData(new[] { 50.0, 25, 15 }, new[] { 50.0, 25 })]
    [InlineData(new[] { 24.0, 15 }, new[] { 24.0 })]
    [InlineData(new[] { 120.0, 90, 60, 30 }, new[] { 120.0, 60, 30 })]
    public void Rates_offered_are_one_family(double[] listed, double[] offered)
    {
        var camera = new CameraDevice("cam", CameraDevice.Summarize(listed.Select(rate => new CameraMode(1920, 1080, rate))));
        Assert.Equal(offered, camera.CommonModes.Select(mode => mode.Rate!.Value));
    }

    [Fact]
    public void A_size_with_only_the_other_familys_rates_is_still_offered()
    {
        var camera = new CameraDevice("cam", CameraDevice.Summarize([new CameraMode(1920, 1080, 60), new CameraMode(1280, 720, 50), new CameraMode(1280, 720, 25)]));
        Assert.Equal([(1080, 60.0), (720, 50.0)], camera.CommonModes.Select(mode => (mode.Height, mode.Rate!.Value)));
    }

    [Fact]
    public void A_camera_below_720p_is_too_low_only_when_its_sizes_are_known()
    {
        var low = new CameraDevice("low", [new CameraMode(640, 480, 30), new CameraMode(800, 600, 30)]);
        Assert.Empty(low.CommonModes);
        Assert.True(low.TooLow);
        Assert.False(new CameraDevice("unread", []).TooLow);
    }

    [Fact]
    public void The_live_numbers_cover_the_whole_time_the_camera_is_open()
    {
        // Two seconds at 15 fps, then a minute at 30: the slow start is still the minimum.
        var times = Enumerable.Range(0, 30).Select(i => i / 15.0).Concat(Enumerable.Range(0, 1800).Select(i => 2 + (i / 30.0))).ToList();
        var live = CameraFrameAnalysis.Live(times);
        Assert.Equal(15, live.MinFps, 0);
        Assert.Equal(30, live.MaxFps, 0);
        Assert.Equal(new CameraLive(0, 0), CameraFrameAnalysis.Live([0, 1]));
    }

    [Fact]
    public void Frames_bunched_together_do_not_make_an_impossible_maximum()
    {
        // 30 fps, with two frames a tenth of a millisecond apart.
        var times = Enumerable.Range(0, 120).Select(i => i == 60 ? (59 / 30.0) + 0.0001 : i / 30.0).ToArray();
        var measured = CameraFrameAnalysis.Analyze(times, 640, 480);
        Assert.InRange(measured.MaxFps, 30, 32);
    }

    // Owner 2026-12-26: the tree warns from 1% dropped frames; a few in a long run do not.
    [Theory]
    [InlineData(1796, 4, false)]
    [InlineData(100, 0, false)]
    [InlineData(99, 1, true)]
    [InlineData(100, 1, false)]
    [InlineData(1782, 18, true)]
    public void OnlyOnePercentDroppedFramesOrMoreIsAWarning(int frames, int dropped, bool warns) =>
        Assert.Equal(warns, new CameraMeasurement(1920, 1080, frames, 60, 30, dropped, 40).ManyDropped);
}
