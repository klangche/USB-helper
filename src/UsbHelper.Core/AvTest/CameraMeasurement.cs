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

    /// <summary>The slowest and the fastest rate seen between two frames: one over the longest gap, one over the shortest (#922).</summary>
    public double MinFps { get; init; }

    public double MaxFps { get; init; }

    /// <summary>No frame came, or only one: nothing to measure.</summary>
    public bool HasFrames => Frames >= 2;
}

/// <summary>The camera's rate and dropped frames over the last seconds, for a live meter (#922).</summary>
public sealed record CameraLive(double Fps, int Dropped)
{
    /// <summary>The slowest and fastest rate seen between two frames, in frames per second.</summary>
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

    /// <summary>
    /// The rate and dropped frames over the last <paramref name="window"/> seconds, for the live meter (#922). Only the end
    /// of the list is read, so it stays cheap for an hour of frames.
    /// </summary>
    public static CameraLive Live(IReadOnlyList<double> frameTimes, double window = 2)
    {
        if (frameTimes.Count < 3)
        {
            return new CameraLive(0, 0);
        }
        var from = frameTimes.Count - 1;
        while (from > 0 && frameTimes[^1] - frameTimes[from - 1] <= window)
        {
            from--;
        }
        var recent = new double[frameTimes.Count - from];
        for (var i = 0; i < recent.Length; i++)
        {
            recent[i] = frameTimes[from + i];
        }
        var measured = Analyze(recent, 0, 0);
        return new CameraLive(measured.Fps, measured.Dropped) { MinFps = measured.MinFps, MaxFps = measured.MaxFps, WorstGapMs = measured.WorstGapMs };
    }

    /// <param name="frameTimes">When each frame arrived, in seconds, in order.</param>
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
        var longest = gaps.Max();
        var shortest = gaps.Min();
        return new CameraMeasurement(width, height, frameTimes.Count, seconds, seconds > 0 ? gaps.Length / seconds : 0, dropped, longest * 1000)
        {
            MinFps = longest > 0 ? 1 / longest : 0,
            MaxFps = shortest > 0 ? 1 / shortest : 0,
        };
    }
}
