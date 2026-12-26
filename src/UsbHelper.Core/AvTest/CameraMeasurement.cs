namespace UsbHelper.Core.AvTest;

/// <summary>What a short camera run showed (#876): facts only, never a rating.</summary>
/// <param name="Width">Picture width the camera actually delivered.</param>
/// <param name="Height">Picture height the camera actually delivered.</param>
/// <param name="Frames">Frames received.</param>
/// <param name="Seconds">From the first frame to the last.</param>
/// <param name="Fps">Frames per second delivered.</param>
/// <param name="Dropped">Frames missing from the steady rhythm: a gap of two intervals is one dropped frame.</param>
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
        var sorted = (double[])gaps.Clone();
        Array.Sort(sorted);
        var typical = sorted[sorted.Length / 2];
        var dropped = typical <= 0 ? 0 : gaps.Where(gap => gap >= GapRatio * typical).Sum(gap => (int)Math.Round(gap / typical) - 1);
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
