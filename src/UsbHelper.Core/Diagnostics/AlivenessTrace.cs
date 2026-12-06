namespace UsbHelper.Core.Diagnostics;

/// <summary>A mark on the aliveness strip (#470): what happened, drawn as a short shape on the line.</summary>
public enum TraceMark
{
    /// <summary>A device connected: a bump up.</summary>
    Connect,

    /// <summary>A device disconnected: a dip down.</summary>
    Disconnect,

    /// <summary>A log entry that changes nothing: a small tick.</summary>
    Tick,

    /// <summary>A device dropped and came back (measured instability): ripples.</summary>
    Ripple,
}

/// <summary>From <see cref="At"/> on, the line is at <see cref="Level"/>; null while the watcher does not answer.</summary>
public sealed record TraceLevel(DateTimeOffset At, double? Level);

/// <summary>A <see cref="TraceMark"/> at the time it happened.</summary>
public sealed record TraceMarkAt(DateTimeOffset At, TraceMark Mark);

/// <summary>
/// What the aliveness strip (#470) draws: the line's level over the last <see cref="Window"/>, and the marks in it.
/// The level is a share of the strip's half-height, 0 on the centre line. Above it is the app's rating, below it a
/// measured problem; the app's rating always wins over what is connected. No heartbeat: only events add marks.
/// </summary>
public sealed class AlivenessTrace(TimeProvider? clock = null)
{
    /// <summary>How far back the strip shows.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(30);

    private readonly TimeProvider clock = clock ?? TimeProvider.System;
    private readonly List<TraceLevel> levels = [];
    private readonly List<TraceMarkAt> marks = [];

    /// <summary>The level changes, oldest first; the first one may be older than the window: the level at its left edge.</summary>
    public IReadOnlyList<TraceLevel> Levels
    {
        get
        {
            Prune();
            return levels;
        }
    }

    /// <summary>The marks of the last <see cref="Window"/>, oldest first.</summary>
    public IReadOnlyList<TraceMarkAt> Marks
    {
        get
        {
            Prune();
            return marks;
        }
    }

    /// <summary>
    /// The line's level: none while the watcher does not answer; −0.5 when the app rates the setup unstable or a problem
    /// was measured; +0.25 when potentially unstable; 0 with nothing connected on external ports; +0.75 otherwise.
    /// </summary>
    public static double? Level(OutcomeKind rating, bool measuredProblem, int connected, bool answering) =>
        !answering ? null
        : rating == OutcomeKind.Unstable || measuredProblem ? -0.5
        : rating == OutcomeKind.PotentiallyUnstable ? 0.25
        : connected == 0 ? 0.0
        : 0.75;

    /// <summary>Records the level from now on; the same level as the last one is not recorded again.</summary>
    public void SetLevel(double? level)
    {
        Prune();
        if (levels.Count == 0 || levels[^1].Level != level)
        {
            levels.Add(new(clock.GetUtcNow(), level));
        }
    }

    /// <summary>Records a mark now.</summary>
    public void Mark(TraceMark mark)
    {
        Prune();
        marks.Add(new(clock.GetUtcNow(), mark));
    }

    // Forgets what has scrolled out of the window, but keeps the level in force at its left edge.
    private void Prune()
    {
        var edge = clock.GetUtcNow() - Window;
        marks.RemoveAll(mark => mark.At < edge);
        var before = levels.FindLastIndex(level => level.At < edge);
        if (before > 0)
        {
            levels.RemoveRange(0, before);
        }
    }
}
