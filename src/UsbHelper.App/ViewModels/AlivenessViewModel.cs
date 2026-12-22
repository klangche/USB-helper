using System.Globalization;
using UsbHelper.App.Resources;
using UsbHelper.Core.Detection;
using UsbHelper.Core.Diagnostics;

namespace UsbHelper.App.ViewModels;

/// <summary>
/// The aliveness strip at the bottom of the main window (#470, #473): "Watching" or "Not answering", the line, and the
/// time of the last log line. The line's level follows the app's rating; plugs and log lines mark it.
/// </summary>
public sealed class AlivenessViewModel(TimeProvider? clock = null) : ObservableObject
{
    private readonly TimeProvider clock = clock ?? TimeProvider.System;
    private bool answering = true;
    private bool paused;
    private string lastEventText = "";
    private (OutcomeKind Rating, bool Measured, int External)? rated;

    public AlivenessTrace Trace { get; } = new(clock);

    /// <summary>Whether the USB watcher answers (#472); false while live updates are off.</summary>
    public bool Answering
    {
        get => answering;
        set
        {
            if (SetField(ref answering, value))
            {
                OnPropertyChanged(nameof(StatusText));
                SetLevel();
            }
        }
    }

    /// <summary>A report file is open (owner 2026-12-22): the line stops and says so, and plugs, log lines and philosophy changes leave it alone.</summary>
    public bool Paused
    {
        get => paused;
        set
        {
            if (SetField(ref paused, value))
            {
                OnPropertyChanged(nameof(StatusText));
                SetLevel();
            }
        }
    }

    public string StatusText => paused ? Strings.AlivenessSimulating : answering ? Strings.AlivenessWatching : Strings.AlivenessNotAnswering;

    /// <summary>"last event 09:30:05", in local time; empty before the first log line.</summary>
    public string LastEventText
    {
        get => lastEventText;
        private set => SetField(ref lastEventText, value);
    }

    /// <summary>The app's rating of the setup, whether a problem was measured (a reconnect), and what is on external ports.</summary>
    public void Rated(OutcomeKind rating, bool measuredProblem, int external)
    {
        rated = (rating, measuredProblem, external);
        SetLevel();
    }

    /// <summary>A log line: the last event, and a tick on the line.</summary>
    public void Logged(LogEntry entry)
    {
        if (paused)
        {
            return;
        }
        LastEventText = string.Format(CultureInfo.CurrentCulture, Strings.AlivenessLastEvent,
            TimeZoneInfo.ConvertTime(entry.Time, clock.LocalTimeZone).ToString("HH:mm:ss", CultureInfo.InvariantCulture));
        Trace.Mark(TraceMark.Tick);
    }

    /// <summary>
    /// A batch of USB changes: one mark for each kind of plug in it. A plug and an unplug together show as the plug: at
    /// the same moment their bump and dip would cancel out (owner decision on #568).
    /// </summary>
    public void Changed(IReadOnlyList<UsbChange> changes)
    {
        if (paused)
        {
            return;
        }
        var kinds = changes.Select(change => change.Kind).ToHashSet();
        if (kinds.Contains(UsbChangeKind.Added))
        {
            kinds.Remove(UsbChangeKind.Removed);
        }
        foreach (var kind in kinds)
        {
            if (kind switch
            {
                UsbChangeKind.Added => TraceMark.Connect,
                UsbChangeKind.Removed => TraceMark.Disconnect,
                UsbChangeKind.Reconnected => TraceMark.Ripple,
                _ => (TraceMark?)null,
            } is { } mark)
            {
                Trace.Mark(mark);
            }
        }
    }

    /// <summary>
    /// A labelled moment: the user picked another philosophy (#618), or an update step (#633). The line restarts from the
    /// centre with the text beside it.
    /// </summary>
    public void Switched(string name, bool restarts = true)
    {
        if (!paused)
        {
            Trace.Switched(name, restarts);
        }
    }

    private void SetLevel()
    {
        if (paused || !answering)
        {
            Trace.SetLevel(null);
        }
        else if (rated is { } now)
        {
            Trace.SetLevel(AlivenessTrace.Level(now.Rating, now.Measured, now.External, answering: true));
        }
    }
}
