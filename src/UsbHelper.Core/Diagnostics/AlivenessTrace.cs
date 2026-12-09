using UsbHelper.Core.Detection;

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
/// A labelled moment at <see cref="At"/>: the user picked the philosophy <see cref="Name"/> (#618), or an update step
/// (#633). <see cref="Low"/>: its label sits low on the strip, every other one, so two at once do not overlap; fixed when
/// recorded, so a label does not jump when an older one scrolls out. <see cref="Restarts"/>: the line starts again from
/// the centre line (a philosophy switch); false for a user action (#714), which changes nothing measured.
/// </summary>
public sealed record TraceSwitch(DateTimeOffset At, string Name, bool Low = false, bool Restarts = true);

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
    private readonly List<TraceSwitch> switches = [];

    /// <summary>The level changes, oldest first, back to <see cref="Window"/> and <see cref="Reach"/>; the first one may be older: the level at that edge.</summary>
    public IReadOnlyList<TraceLevel> Levels
    {
        get
        {
            Prune();
            return levels;
        }
    }

    /// <summary>The marks of the last <see cref="Window"/> and <see cref="Reach"/>, oldest first.</summary>
    public IReadOnlyList<TraceMarkAt> Marks
    {
        get
        {
            Prune();
            return marks;
        }
    }

    /// <summary>The labelled moments (philosophy switches, update steps) of the last <see cref="Window"/> and <see cref="Reach"/>, oldest first (#618).</summary>
    public IReadOnlyList<TraceSwitch> Switches
    {
        get
        {
            Prune();
            return switches;
        }
    }

    /// <summary>
    /// A labelled moment: the user picked another philosophy (#618), or an update step (#633). With
    /// <paramref name="restarts"/> the line restarts from the centre line and glides to its level; a user action (#714)
    /// only puts its label on the strip.
    /// </summary>
    public void Switched(string name, bool restarts = true)
    {
        Prune();
        switches.Add(new(clock.GetUtcNow(), name, switches.Count > 0 && !switches[^1].Low, restarts));
        Changed?.Invoke();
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
            Changed?.Invoke();
        }
    }

    /// <summary>A level or a mark was added.</summary>
    public event Action? Changed;

    /// <summary>
    /// A copy of the levels and marks as they are now, for the strip's render thread: it does not change with this trace.
    /// </summary>
    public AlivenessTrace Copy()
    {
        var copy = new AlivenessTrace(clock);
        copy.levels.AddRange(Levels);
        copy.marks.AddRange(marks);
        copy.switches.AddRange(switches);
        return copy;
    }

    /// <summary>
    /// What is plugged into the computer's own ports that are not built in: a hub with its devices counts once. 0 is the
    /// strip's "nothing connected".
    /// </summary>
    public static int ExternalCount(IReadOnlyList<UsbNode> tree) =>
        tree.SelectMany(controller => controller.Children).SelectMany(rootHub => rootHub.Children)
            .Count(port => port.Kind == UsbNodeKind.Port && port.Children.Count > 0 && PortTesting.Connectable(port) != false);

    /// <summary>
    /// Records a mark now. A tick within <see cref="Together"/> of another mark is the log line of that same event, so it
    /// is not kept: it would bend the other mark's shape.
    /// </summary>
    public void Mark(TraceMark mark)
    {
        Prune();
        var now = clock.GetUtcNow();
        if (mark == TraceMark.Tick)
        {
            if (marks.Any(other => other.Mark != TraceMark.Tick && now - other.At < Together))
            {
                return;
            }
        }
        else
        {
            marks.RemoveAll(other => other.Mark == TraceMark.Tick && now - other.At < Together);
        }
        marks.Add(new(now, mark));
        Changed?.Invoke();
    }

    /// <summary>Marks this close in time belong to one event.</summary>
    public static readonly TimeSpan Together = TimeSpan.FromMilliseconds(500);

    /// <summary>The level in force at <paramref name="at"/>: null before the first level and while the watcher does not answer.</summary>
    public double? TargetAt(DateTimeOffset at)
    {
        double? level = null;
        foreach (var change in levels)
        {
            if (change.At > at)
            {
                break;
            }
            level = change.Level;
        }
        return level;
    }

    /// <summary>
    /// Where the line is at <paramref name="at"/>, in shares of the strip's half-height: the level, gliding over
    /// <see cref="Glide"/> after a change, with the marks on it. Null where nothing is drawn.
    /// </summary>
    public double? ValueAt(DateTimeOffset at)
    {
        double? level = null;
        var since = DateTimeOffset.MinValue;
        foreach (var change in levels)
        {
            if (change.At > at)
            {
                break;
            }
            level = change.Level;
            since = change.At;
        }
        if (level is not { } target)
        {
            return null;
        }
        // After a philosophy switch the line starts again from the centre line (#618).
        var restart = DateTimeOffset.MinValue;
        foreach (var change in switches)
        {
            if (change.At <= at && change.Restarts)
            {
                restart = change.At;
            }
        }
        if (restart > since)
        {
            since = restart;
        }
        var value = target;
        if (at - since < Glide)
        {
            // The average of the level over the glide time; while the watcher was dead the line takes its new level at once.
            var sum = 0.0;
            for (var i = 0; i < GlideSamples; i++)
            {
                var sample = at - (Glide * i / GlideSamples);
                sum += sample < restart ? 0 : TargetAt(sample) ?? target;
            }
            value = sum / GlideSamples;
        }
        foreach (var mark in marks)
        {
            value += MarkSize * Shape(mark.Mark, (at - mark.At).TotalMilliseconds);
        }
        return value;
    }

    /// <summary>How long a level change takes.</summary>
    public static readonly TimeSpan Glide = TimeSpan.FromMilliseconds(600);

    private const int GlideSamples = 24;

    // The owner's choice in the mockup (#470): marks at three times their base size.
    private const double MarkSize = 3;

    // A mark's height ms milliseconds after it (negative: before), in shares of the half-height at size 1. Each rises
    // smoothly to its peak and decays after it; a ripple is six small alternating blips.
    private static double Shape(TraceMark mark, double ms) => mark switch
    {
        TraceMark.Connect => 0.2 * Pulse(ms, 90, 320),
        TraceMark.Disconnect => -0.2 * Pulse(ms, 90, 320),
        TraceMark.Tick => 0.1 * Pulse(ms, 70, 220),
        _ => Ripple(ms),
    };

    // A plain loop: this runs for every mark at every sample of every frame, so it must not allocate.
    private static double Ripple(double ms)
    {
        var sum = 0.0;
        for (var k = 0; k < 6; k++)
        {
            sum += 0.18 * (k % 2 == 1 ? 1 : -1) * Pulse(ms - (k * 230), 70, 200);
        }
        return sum;
    }

    private static double Pulse(double ms, double rise, double decay) =>
        ms < -4 * rise || ms > 12 * decay ? 0 : ms < 0 ? Math.Exp(-(ms * ms) / (2 * rise * rise)) : Math.Exp(-ms / decay);

    /// <summary>
    /// How far past its time a mark or a level change can still show: a mark's tail, or a glide. Kept that much longer
    /// than <see cref="Window"/>, so nothing snaps away at the strip's left edge.
    /// </summary>
    public static readonly TimeSpan Reach = TimeSpan.FromSeconds(5);

    // Forgets what has scrolled out of the window and its reach, but keeps the level in force at that edge.
    private void Prune()
    {
        var edge = clock.GetUtcNow() - Window - Reach;
        marks.RemoveAll(mark => mark.At < edge);
        switches.RemoveAll(change => change.At < edge);
        var before = levels.FindLastIndex(level => level.At < edge);
        if (before > 0)
        {
            levels.RemoveRange(0, before);
        }
    }
}
