namespace UsbHelper.Core.AvTest;

/// <summary>What a short camera run showed (#876): facts only, never a rating.</summary>
/// <param name="Width">Picture width the camera actually delivered.</param>
/// <param name="Height">Picture height the camera actually delivered.</param>
/// <param name="Frames">Frames received.</param>
/// <param name="Seconds">From the first frame to the last.</param>
/// <param name="Fps">Frames per second delivered.</param>
/// <param name="Dropped">
/// Frames dropped, going by the camera's own capture times: a gap of two intervals is one dropped frame, unless the frames
/// around it make the time up. What is shown on screen plays no part. Where a frame was lost cannot be told from this.
/// </param>
/// <param name="WorstGapMs">The longest time between two frames, in milliseconds.</param>
public sealed record CameraMeasurement(int Width, int Height, int Frames, double Seconds, double Fps, int Dropped, double WorstGapMs)
{
    /// <summary>The picture format the camera sends over USB (YUY2, NV12, MJPEG...); null when the system does not say (#922).</summary>
    public string? Format { get; init; }

    /// <summary>The slowest and the fastest rate over any one second of the run; the average for a shorter run.</summary>
    public double MinFps { get; init; }

    public double MaxFps { get; init; }

    /// <summary>No frame came, or only one: nothing to measure.</summary>
    public bool HasFrames => Frames >= 2;

    /// <summary>
    /// At least 1% of the frames were dropped, so the tree warns (owner 2026-12-26); fewer stay in the test results only.
    /// </summary>
    public bool ManyDropped => Dropped > 0 && Dropped * 100L >= (long)Frames + Dropped;
}

/// <summary>The camera's rate and dropped frames since it was opened, for a live meter (#922).</summary>
public sealed record CameraLive(double Fps, int Dropped)
{
    /// <summary>The slowest and fastest rate over any one second, in frames per second.</summary>
    public double MinFps { get; init; }

    public double MaxFps { get; init; }

    /// <summary>The longest gap between two frames, in milliseconds.</summary>
    public double WorstGapMs { get; init; }
}

/// <summary>Measures frame times (#876). Pure arithmetic, so a camera reads the same on Windows and macOS.</summary>
public static class CameraFrameAnalysis
{
    /// <summary>A gap this many intervals long or more counts as dropped frames.</summary>
    public const double GapRatio = 1.5;

    /// <summary>How many frames on each side of a long gap may make its time up.</summary>
    private const int Nearby = 4;

    /// <summary>Min and max are rates counted over at least this many seconds, never from a single gap.</summary>
    public const double RateSpan = 1;

    /// <summary>How often the live numbers are worked out: they cover every frame since the camera was opened, so less often the more there are.</summary>
    public static double LiveEveryMs(int frames) => 500 + (frames / 100.0);

    /// <summary>The numbers since the camera was opened, for the live meter.</summary>
    public static CameraLive Live(IReadOnlyList<double> frameTimes)
    {
        if (frameTimes.Count < 3)
        {
            return new CameraLive(0, 0);
        }
        var measured = Analyze(frameTimes, 0, 0);
        return new CameraLive(measured.Fps, measured.Dropped) { MinFps = measured.MinFps, MaxFps = measured.MaxFps, WorstGapMs = measured.WorstGapMs };
    }

    // A camera's timestamps can be uneven: a frame stamped late and the next ones early, with none lost. So the normal
    // interval is an average, and a long gap counts only as far as the frames around it are short.
    private static int Missing(IReadOnlyList<double> times, double[] gaps)
    {
        // The mean of the middle half of the gaps: the median would be one of the two lengths of an uneven pair.
        var sorted = (double[])gaps.Clone();
        Array.Sort(sorted);
        var typical = sorted[(sorted.Length / 4)..(sorted.Length - (sorted.Length / 4))].Average();
        if (typical <= 0)
        {
            return 0;
        }
        var missing = 0;
        for (var i = 0; i < gaps.Length; i++)
        {
            if (gaps[i] < GapRatio * typical)
            {
                continue;
            }
            var from = Math.Max(0, i - Nearby);
            var to = Math.Min(times.Count - 1, i + 1 + Nearby);
            var shortfall = (int)Math.Round((times[to] - times[from]) / typical) - (to - from);
            missing += Math.Clamp((int)Math.Round(gaps[i] / typical) - 1, 0, Math.Max(0, shortfall));
        }
        return missing;
    }

    /// <param name="frameTimes">When the camera captured each frame, in seconds, in order.</param>
    public static CameraMeasurement Analyze(IReadOnlyList<double> frameTimes, int width, int height)
    {
        if (frameTimes.Count < 2)
        {
            return new CameraMeasurement(width, height, frameTimes.Count, 0, 0, 0, 0);
        }
        var gaps = new double[frameTimes.Count - 1];
        for (var i = 0; i < gaps.Length; i++)
        {
            gaps[i] = frameTimes[i + 1] - frameTimes[i];
        }
        var dropped = Missing(frameTimes, gaps);
        var seconds = frameTimes[^1] - frameTimes[0];
        var fps = seconds > 0 ? gaps.Length / seconds : 0;
        var (slowest, fastest, from) = (double.MaxValue, 0.0, 0);
        for (var i = 1; i < frameTimes.Count; i++)
        {
            while (from + 1 < i && frameTimes[i] - frameTimes[from + 1] >= RateSpan)
            {
                from++;
            }
            var span = frameTimes[i] - frameTimes[from];
            if (span >= RateSpan)
            {
                slowest = Math.Min(slowest, (i - from) / span);
                fastest = Math.Max(fastest, (i - from) / span);
            }
        }
        return new CameraMeasurement(width, height, frameTimes.Count, seconds, fps, dropped, gaps.Max() * 1000)
        {
            MinFps = fastest > 0 ? slowest : fps,
            MaxFps = fastest > 0 ? fastest : fps,
        };
    }
}
