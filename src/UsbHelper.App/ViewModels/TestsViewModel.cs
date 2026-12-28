using System.Collections.ObjectModel;
using System.Globalization;
using UsbHelper.App.Resources;
using UsbHelper.Core.AvTest;
using UsbHelper.Core.Detection;
using UsbHelper.Core.Throughput;
using UsbHelper.Core.Topology;

namespace UsbHelper.App.ViewModels;

/// <summary>What the tests look at: the tree, and the USB 2 halves of hubs shown as one (<see cref="PortTree.OtherHalves"/>).</summary>
public sealed record TestsSnapshot(IReadOnlyList<UsbNode> Tree, IReadOnlyDictionary<string, HubHalf> OtherHalves);

/// <summary>
/// The Tests window (#587, #715): one tick per test, all ticked from the start, Start and Stop, the live results and a
/// live log of what the tests see.
/// Speed watches the traffic of drives and network adapters (never reading or writing them itself) about once a second
/// while running; Reconnects counts plugs, unplugs and reconnects per device. Facts only: no test changes a count or a
/// rating. The same on Windows and macOS. Record and read on the UI thread; counters are read off it.
/// </summary>
public sealed class TestsViewModel : ObservableObject
{
    /// <summary>How often Speed reads the counters while running.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    private readonly Func<TestsSnapshot> snapshot;
    private readonly TimeProvider clock;
    private readonly Dictionary<string, ReconnectRow> reconnects = [];
    private ThroughputHistory history;
    private IDisposable? ticker;
    private DateTimeOffset started;
    // Speed is the least important test: never ticked from the start (owner, 2026-12-17).
    private bool speed;
    private bool reconnectsTicked = true;
    private bool running;
    private bool sampling;
    private string elapsedText = "";

    public TestsViewModel(Func<TestsSnapshot> snapshot, TimeProvider? clock = null)
    {
        this.snapshot = snapshot;
        this.clock = clock ?? TimeProvider.System;
        history = new ThroughputHistory(this.clock);
        StartCommand = new RelayCommand(Start, () => !running && (speed || reconnectsTicked || Av.AnyTicked));
        StopCommand = new RelayCommand(() => _ = StopWithNotesAsync(), () => running);
        Av.Changed = StartCommand.Refresh;
        Av.RemainingSeconds = () => deadline is { } end ? Math.Max(0, (end - this.clock.GetUtcNow()).TotalSeconds) : null;
        Av.Log = Note;
        Av.LinkOf = LinkOf;
        Av.Refresh();
        _ = Av.RefreshCamerasAsync();
        RunSpeedTestCommand = new RelayCommand(() => _ = RunSpeedTest(), () => !testRunning && TestDrives.Any(choice => choice.IsChecked));
        CancelSpeedTestCommand = new RelayCommand(() => testCancel?.Cancel(), () => testRunning);
        ClearCommand = new RelayCommand(Clear, () => !running && !testRunning);
    }

    private CancellationTokenSource? testCancel;
    private bool testRunning;
    private IDisposable? awake;

    /// <summary>
    /// Keeps the system from pausing the app while a test runs (macOS App Nap would stop the counters and the timer as
    /// soon as the window is covered, #848); set by the app where the system needs it. Returns null where it has none.
    /// </summary>
    public Func<IDisposable?>? KeepAwake { get; set; }

    /// <summary>One checkbox per drive the Speed test can use.</summary>
    public ObservableCollection<DriveChoice> TestDrives { get; } = [];

    /// <summary>One line per drive tested: its numbers and verdict, or why it could not be tested.</summary>
    public ObservableCollection<SpeedTestRow> SpeedTestRows { get; } = [];

    public RelayCommand RunSpeedTestCommand { get; }

    public RelayCommand CancelSpeedTestCommand { get; }

    public RelayCommand ClearCommand { get; }

    public bool IsTestRunning => testRunning;

    public bool HasTestDrives => TestDrives.Count > 0;

    public bool HasNoTestDrives => TestDrives.Count == 0;

    /// <summary>Looks for drives again; the window calls it when it opens. Drives found before keep their tick; new ones start unticked: a test writes to a drive, so it is never pre-ticked.</summary>
    public void RefreshDrives()
    {
        var before = TestDrives.ToDictionary(choice => choice.Drive.Path, choice => choice.IsChecked);
        TestDrives.Clear();
        foreach (var drive in DriveLister())
        {
            TestDrives.Add(new DriveChoice(drive, before.GetValueOrDefault(drive.Path, false), RunSpeedTestCommand.Refresh));
        }
        RunSpeedTestCommand.Refresh();
        OnPropertyChanged(nameof(HasTestDrives));
        OnPropertyChanged(nameof(HasNoTestDrives));
    }

    /// <summary>Tests every ticked drive one after the other (#848), each with a file sized to its free space; cancellable.</summary>
    public async Task RunSpeedTest()
    {
        var chosen = TestDrives.Where(choice => choice.IsChecked).Select(choice => choice.Drive).ToList();
        if (testRunning || chosen.Count == 0)
        {
            return;
        }
        SpeedTestRows.Clear();
        testRunning = true;
        testCancel = new CancellationTokenSource();
        awake = KeepAwake?.Invoke();
        NotifyTest();
        try
        {
            foreach (var drive in chosen)
            {
                var row = new SpeedTestRow(drive.Name);
                SpeedTestRows.Add(row);
                Note(string.Format(CultureInfo.CurrentCulture, Strings.TestSpeedLogStart, drive.Name));
                try
                {
                    var token = testCancel.Token;
                    var result = await Task.Run(() => SpeedTestRunner(drive.Path, drive.FreeBytes, part => row.Status = part switch
                    {
                        0 => Strings.TestSpeedWriting,
                        1 => Strings.TestSpeedReading,
                        2 => Strings.TestSpeedMedium,
                        _ => Strings.TestSpeedTiny,
                    }, token), token);
                    row.Finish(result, DiskSpeedTest.Verdict(result) switch
                    {
                        SpeedVerdict.Slow => Strings.TestSpeedVerdictSlow,
                        SpeedVerdict.Moderate => Strings.TestSpeedVerdictModerate,
                        _ => Strings.TestSpeedVerdictFast,
                    });
                    Note(string.Format(CultureInfo.CurrentCulture, Strings.TestSpeedLogDone, drive.Name, row.Write, row.Read, row.Medium, row.Tiny));
                }
                catch (OperationCanceledException)
                {
                    row.Status = Strings.TestSpeedCancelled;
                    break;
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    row.Status = string.Format(CultureInfo.CurrentCulture, Strings.TestSpeedFailed, exception.Message);
                    Note(row.Status);
                }
            }
        }
        finally
        {
            testRunning = false;
            testCancel.Dispose();
            testCancel = null;
            if (!running)
            {
                awake?.Dispose();
                awake = null;
            }
            NotifyTest();
        }
    }

    /// <summary>Empties every result and the live log, so the next run starts clean. Not while a test runs.</summary>
    private void Clear()
    {
        SpeedRows.Clear();
        ReconnectRows.Clear();
        reconnects.Clear();
        NotMeasured.Clear();
        found.Clear();
        SpeedTestRows.Clear();
        LiveLog.Clear();
        LastRun = null;
        Av.Warnings.Clear();
        WarningsChanged?.Invoke();
        history = new ThroughputHistory(clock);
        readings = 0;
        speedRan = false;
        reconnectsRan = false;
        ElapsedText = "";
        TimeLeft = "";
        Notify();
        ClearCommand.Refresh();
    }

    private void NotifyTest()
    {
        RunSpeedTestCommand.Refresh();
        CancelSpeedTestCommand.Refresh();
        ClearCommand.Refresh();
        OnPropertyChanged(nameof(IsTestRunning));
    }

    /// <summary>The drives the Speed test offers (#848); set by the app, empty means none.</summary>
    public Func<IReadOnlyList<TestDrive>> DriveLister { get; set; } = DiskSpeedTest.Drives;

    /// <summary>Runs the Speed test on a drive (path, free bytes, which part is running); replaced in tests.</summary>
    public Func<string, long, Action<int>, CancellationToken, SpeedTestResult> SpeedTestRunner { get; set; } = DiskSpeedTest.Run;

    /// <summary>Reads the counters; null where the system has none, and Speed then shows nothing.</summary>
    public IThroughputReader? Reader { get; set; }

    /// <summary>Calls the given work every <see cref="Interval"/> on the UI thread until disposed; set by the app.</summary>
    public Func<TimeSpan, Func<Task>, IDisposable>? Ticker { get; set; }

    /// <summary>The microphone and speaker tests (#872).</summary>
    public AvTestsViewModel Av { get; set; } = new();

    /// <summary>The network adapter the user picked: in, out, ping and link, from the system's own numbers.</summary>
    public NetworkMonitor Network { get; set; } = new();

    public RelayCommand StartCommand { get; }

    public RelayCommand StopCommand { get; }

    /// <summary>Called with each user action here, for the log and the aliveness strip (#714); set by the main view model.</summary>
    public Action<string>? Did { get; set; }

    /// <summary>
    /// False where USB changes cannot be followed (an operating system without detection): Reconnects then says it cannot
    /// watch, instead of "nothing plugged" (#715).
    /// </summary>
    public bool DetectionAvailable { get; set; } = true;

    public bool Speed
    {
        get => speed;
        set
        {
            if (SetField(ref speed, value))
            {
                if (value)
                {
                    Network.Refresh();
                }
                StartCommand.Refresh();
            }
        }
    }

    public bool Reconnects
    {
        get => reconnectsTicked;
        set
        {
            if (SetField(ref reconnectsTicked, value))
            {
                StartCommand.Refresh();
            }
        }
    }

    public bool IsRunning
    {
        get => running;
        private set
        {
            if (SetField(ref running, value))
            {
                StartCommand.Refresh();
                StopCommand.Refresh();
                OnPropertyChanged(nameof(IsIdle));
                ResetTargetCommand.Refresh();
                ClearCommand.Refresh();
                OnPropertyChanged(nameof(ButtonText));
            }
        }
    }

    /// <summary>The ticks can change only while no test runs.</summary>
    public bool IsIdle => !running;

    /// <summary>"Running 0:42", or "Stopped after 1:05"; empty before the first run.</summary>
    public string ElapsedText
    {
        get => elapsedText;
        private set
        {
            if (SetField(ref elapsedText, value))
            {
                OnPropertyChanged(nameof(ButtonText));
            }
        }
    }

    /// <summary>"Remaining 14:18" while a run with a time limit is on; empty otherwise.</summary>
    public string RemainingText => TimeLeft.Length == 0 ? "" : string.Format(CultureInfo.CurrentCulture, Strings.TestsRemaining, TimeLeft);

    /// <summary>The time left alone, "14:18"; empty without an end time or a run.</summary>
    public string TimeLeft
    {
        get;
        private set
        {
            if (SetField(ref field, value))
            {
                OnPropertyChanged(nameof(RemainingText));
            }
        }
    } = "";

    // Both from the same second, so running and remaining always add up to the set time.
    private void ShowTimes()
    {
        ElapsedText = string.Format(CultureInfo.CurrentCulture, Strings.TestsRunning, Elapsed());
        TimeLeft = deadline is { } end ? Span(Math.Max(0, Math.Ceiling((end - started).TotalSeconds) - ElapsedSeconds())) : "";
    }

    private double ElapsedSeconds() => Math.Floor((clock.GetUtcNow() - started).TotalSeconds);

    private static string Span(double seconds) =>
        TimeSpan.FromSeconds(seconds).ToString(seconds < 3600 ? @"m\:ss" : @"h\:mm\:ss", CultureInfo.InvariantCulture);

    /// <summary>The main window's Tests button: "Tests · Running 0:42" while a run is on, so a closed window hides nothing (#715).</summary>
    public string ButtonText => running ? $"{Strings.TestsButton} · {elapsedText}" : Strings.TestsButton;

    /// <summary>Every drive or adapter with counters, then each hub or dock with any below it, in the tree's order.</summary>
    public ObservableCollection<SpeedRow> SpeedRows { get; } = [];

    public ObservableCollection<ReconnectRow> ReconnectRows { get; } = [];

    /// <summary>The most lines <see cref="LiveLog"/> keeps; older ones scroll out.</summary>
    public const int LiveLogLength = 1000;

    /// <summary>
    /// What the tests saw, newest at the bottom, "09:30:05  Samsung T7: read 412 MB/s, write 0 B/s" (#715): the start and
    /// stop, each device whose counters were found, every second a device moved data, and every plug, unplug and reconnect.
    /// </summary>
    public ObservableCollection<string> LiveLog { get; } = [];

    /// <summary>
    /// Devices Speed cannot measure, by name (#715): the system keeps traffic counters only for drives and network
    /// adapters, so a mouse, a headset or a camera is listed here, never shown as 0.
    /// </summary>
    public ObservableCollection<string> NotMeasured { get; } = [];

    /// <summary>Tests chosen by the owner that are not built yet: shown as coming, never ticked, never a result.</summary>
    public static IReadOnlyList<string> ComingTests { get; } = [Strings.TestsSystemLogComing];

    public bool HasSpeedResults => SpeedRows.Count > 0;

    public bool HasNotMeasured => NotMeasured.Count > 0;

    /// <summary>Speed runs, but only one reading is in: rates need two.</summary>
    public bool ShowsMeasuring => running && speedRan && speedAvailable && readings < 2 && SpeedRows.Count == 0;

    /// <summary>Speed was stopped before two readings were in: no rate was measured.</summary>
    public bool ShowsStoppedEarly => !running && speedRan && speedAvailable && readings < 2 && SpeedRows.Count == 0;

    /// <summary>Speed ran, two readings or more, and nothing had counters.</summary>
    public bool ShowsNoSpeed => speedRan && speedAvailable && readings >= 2 && SpeedRows.Count == 0;

    /// <summary>Speed was ticked, but this system gives no counters at all.</summary>
    public bool ShowsSpeedUnavailable => speedRan && !speedAvailable;

    /// <summary>Reconnects ran (or runs): its heading shows.</summary>
    public bool ShowsReconnects => reconnectsRan;

    public bool ShowsNoReconnects => reconnectsRan && DetectionAvailable && ReconnectRows.Count == 0;

    /// <summary>Reconnects was ticked, but USB changes cannot be followed here.</summary>
    public bool ShowsReconnectsUnavailable => reconnectsRan && !DetectionAvailable;

    private bool speedRan;
    private bool reconnectsRan;
    private bool speedAvailable;
    private int readings;
    private readonly HashSet<string> found = [];

    private void Note(string text)
    {
        LiveLog.Add($"{clock.GetLocalNow().ToString("HH:mm:ss", CultureInfo.InvariantCulture)}  {text}");
        while (LiveLog.Count > LiveLogLength)
        {
            LiveLog.RemoveAt(0);
        }
    }

    private void Start()
    {
        history = new ThroughputHistory(clock);
        SpeedRows.Clear();
        ReconnectRows.Clear();
        reconnects.Clear();
        NotMeasured.Clear();
        found.Clear();
        readings = 0;
        speedAvailable = Reader != null;
        speedRan = speed;
        reconnectsRan = reconnectsTicked;
        started = clock.GetUtcNow();
        deadline = Target.Deadline(started);
        frozen = ShownTarget();
        runLines.Clear();
        LastRun = null;
        if (speed)
        {
            Network.Refresh();
        }
        IsRunning = true;
        awake ??= KeepAwake?.Invoke();
        Notify();
        ShowTimes();
        var ticked = new List<string>();
        if (speed)
        {
            ticked.Add(Strings.TestsSpeedHeading);
        }
        if (reconnectsTicked)
        {
            ticked.Add(Strings.TestsReconnectsHeading);
        }
        if (Av.Camera)
        {
            ticked.Add(Strings.TestsCamera);
        }
        if (Av.Microphone)
        {
            ticked.Add(Strings.TestsMicrophone);
        }
        if (Av.Speaker)
        {
            ticked.Add(Strings.TestsSpeaker);
        }
        var startedText = string.Format(CultureInfo.CurrentCulture, Strings.DidTestsStarted, string.Join(", ", ticked));
        Note(startedText);
        if (speed && !speedAvailable)
        {
            Note(Strings.TestsSpeedUnavailable);
        }
        if (reconnectsTicked && !DetectionAvailable)
        {
            Note(Strings.TestsReconnectsUnavailable);
        }
        Did?.Invoke(startedText);
        if (Av.AnyTicked)
        {
            audioTask = RunAudio();
        }
        // The first step reads the baseline; rates follow from the second.
        ticker = Ticker?.Invoke(Interval, Sample);
    }

    private CancellationTokenSource? audioRun;
    private Task? audioTask;

    // The target time and what the run keeps for the PDF (#901).
    /// <summary>The minutes the fields show from the start, and after Reset (#1266).</summary>
    public const int DefaultMinutes = 15;

    // What was set last wins: an end time of day, else the minutes; neither means no limit.
    private int? targetMinutes = DefaultMinutes;
    private TimeSpan? targetEnd;
    private (decimal? Minutes, TimeSpan? End) frozen;
    private DateTimeOffset? deadline;
    private readonly List<string> runLines = [];
    private TestRun? lastRun;

    /// <summary>
    /// The minutes field: empty is no limit. With an end time set it counts down to it. It stands still while a test runs.
    /// </summary>
    public decimal? TargetMinutes
    {
        get => running ? frozen.Minutes : ShownTarget().Minutes;
        set
        {
            if (running || value == TargetMinutes)
            {
                return;
            }
            targetMinutes = value is { } minutes ? (int)Math.Clamp(minutes, 1, TestTarget.MaxMinutes) : null;
            targetEnd = null;
            RefreshTarget();
        }
    }

    private TimeSpan? ShownEnd => running ? frozen.End : ShownTarget().End;

    /// <summary>The end time as the computer writes times; a dash with no limit.</summary>
    public string TargetEndText => ShownEnd is { } end ? TimeOnly.FromTimeSpan(end).ToString("t", CultureInfo.CurrentCulture) : "–";

    /// <summary>The hours to pick an end time from, written as the computer writes them (24 or 12 hour).</summary>
    public IReadOnlyList<string> EndHours { get; } = [.. Enumerable.Range(0, 24).Select(hour => new TimeOnly(hour, 0)
        .ToString(CultureInfo.CurrentCulture.DateTimeFormat.ShortTimePattern.Contains('H', StringComparison.Ordinal) ? "HH" : "h tt", CultureInfo.CurrentCulture))];

    public IReadOnlyList<string> EndMinutes { get; } = [.. Enumerable.Range(0, 60).Select(minute => minute.ToString("00", CultureInfo.InvariantCulture))];

    public int EndHour
    {
        get => ShownEnd?.Hours ?? -1;
        set => PickEnd(value, Math.Max(0, EndMinute), value != EndHour);
    }

    public int EndMinute
    {
        get => ShownEnd?.Minutes ?? -1;
        set => PickEnd(EndHour < 0 ? clock.GetLocalNow().Hour : EndHour, value, value != EndMinute);
    }

    private void PickEnd(int hour, int minute, bool changed)
    {
        if (running || !changed || hour < 0 || minute < 0)
        {
            return;
        }
        targetEnd = new TimeSpan(hour, minute, 0);
        RefreshTarget();
    }

    // The two fields as they stand now: the one that was not set follows the clock.
    private (decimal? Minutes, TimeSpan? End) ShownTarget()
    {
        var now = clock.GetLocalNow();
        if (targetEnd is { } end)
        {
            var until = end - now.TimeOfDay;
            if (until <= TimeSpan.Zero)
            {
                until += TimeSpan.FromDays(1);
            }
            return ((decimal)Math.Ceiling(until.TotalMinutes), end);
        }
        if (targetMinutes is not { } minutes)
        {
            return (null, null);
        }
        var at = now.AddMinutes(minutes).TimeOfDay;
        return (minutes, new TimeSpan(at.Hours, at.Minutes, 0));
    }

    /// <summary>The fields follow the clock: the view calls this every second while no test runs.</summary>
    public void RefreshTarget()
    {
        foreach (var name in new[] { nameof(TargetMinutes), nameof(TargetEndText), nameof(EndHour), nameof(EndMinute) })
        {
            OnPropertyChanged(name);
        }
        ResetTargetCommand.Refresh();
    }

    /// <summary>Back to the default timed test.</summary>
    public RelayCommand ResetTargetCommand => field ??= new RelayCommand(
        () =>
        {
            targetMinutes = DefaultMinutes;
            targetEnd = null;
            RefreshTarget();
        },
        () => !running && (targetEnd != null || targetMinutes != DefaultMinutes));

    /// <summary>The chosen target.</summary>
    public TestTarget Target => targetEnd is { } end ? new TestTarget(TestTargetKind.EndAt, 0, end)
        : targetMinutes is { } minutes ? new TestTarget(TestTargetKind.Minutes, minutes, TimeSpan.Zero)
        : TestTarget.None;

    /// <summary>The last finished run, kept for the PDF until Clear or the next run; null when none.</summary>
    public TestRun? LastRun
    {
        get => lastRun;
        private set => SetField(ref lastRun, value);
    }

    /// <summary>The room name now, for the run's fingerprint; set by the main view model.</summary>
    public Func<string?>? RoomName { get; set; }

    /// <summary>Called when the measured errors change, for the tree's warnings (#916).</summary>
    public Action? WarningsChanged { get; set; }

    /// <summary>The measured errors by device name.</summary>
    public IReadOnlyList<(string Device, string Text)> Warnings => Av.Warnings;

    /// <summary>The fingerprint of the setup and room as they are now (#901).</summary>
    public string CurrentFingerprint() => TestRun.Code(
        null,
        Nodes(snapshot().Tree).Where(node => node.Kind is UsbNodeKind.Device or UsbNodeKind.Hub).Select(node => (node.Id, node.Name)));

    /// <summary>Runs the audio tests; a run with only audio ticked ends when they do.</summary>
    private async Task RunAudio()
    {
        audioRun = new CancellationTokenSource();
        var mine = audioRun;
        var run = started;
        try
        {
            // With a target the tests go round again until it is reached; without one they run once.
            var round = 0;
            Av.NewTest();
            do
            {
                round++;
                var took = System.Diagnostics.Stopwatch.StartNew();
                // Between rounds the live picture stays closed, so the window does not reload every few seconds.
                await Av.RunAsync(Note, mine.Token, another: deadline != null);
                WarningsChanged?.Invoke();
                // A stopped test still reports what it measured up to then, but never into a newer test.
                if (run == started)
                {
                    // The camera's list of sizes is kept once, from the first round.
                    var camera = round == 1 || Av.CameraDescription.Length == 0 ? Av.RunCameraText
                        : Av.RunCameraText == Av.CameraDescription ? "" : Av.RunCameraText.Replace(Av.CameraDescription + "\n", "");
                    foreach (var text in new[] { camera, Av.RunMicrophoneText, Av.RunSpeakerText }.Where(text => text.Length > 0))
                    {
                        var line = deadline == null ? text : string.Format(CultureInfo.CurrentCulture, Strings.TestsRound, round, text);
                        runLines.Add(line);
                        // Stop has already saved the run: the result that arrives now is added to it.
                        if (!running && LastRun is { } saved && saved.Start == run)
                        {
                            LastRun = saved with { Lines = [.. saved.Lines, line] };
                        }
                    }
                }
                // A round that ended at once is not repeated in a tight loop.
                if (took.Elapsed < TimeSpan.FromSeconds(1) && deadline != null && !mine.IsCancellationRequested)
                {
                    await Task.Delay(TimeSpan.FromSeconds(1), mine.Token).ContinueWith(_ => { }, TaskScheduler.Default);
                }
            }
            while (deadline is { } end && clock.GetUtcNow() < end && !mine.IsCancellationRequested && !Av.SpeakerFailed && Av.AnyTicked);
        }
        finally
        {
            Av.ResumeLive();
            if (running && audioRun == mine && !mine.IsCancellationRequested && !speed && !reconnectsTicked)
            {
                var timeUp = deadline is { } end && clock.GetUtcNow() >= end;
                Stop();
                if (timeUp)
                {
                    _ = FinishedByTimeAsync();
                }
            }
        }
    }

    /// <summary>
    /// Asks the user for notes on the run (a lagging sound, say); null or empty when none. The text is what a run that
    /// reached its time found, and null when the user stopped it. Set by the view.
    /// </summary>
    public Func<string?, Task<string?>>? AskNotes { get; set; }

    /// <summary>Preview or Duration was chosen. Leaving Duration stops a run at once, keeping what it measured.</summary>
    public void ShowView(string view)
    {
        if (view == "Preview" && IsRunning)
        {
            Stop();
        }
        Av.ShowView(view);
    }

    // Stop by the user: saves the run, then asks what they noticed and adds it to the run for the report.
    private async Task StopWithNotesAsync()
    {
        Stop();
        if (LastRun is { } run)
        {
            await AddNotesAsync(run.Start, null);
        }
    }

    // The set time is reached: the same popup, saying so and what was found, once the last results are in.
    private async Task FinishedByTimeAsync()
    {
        if (LastRun is not { } run)
        {
            return;
        }
        if (audioTask is { } audio)
        {
            await audio;
        }
        // A new run or Clear while waiting: nothing to say about the old one.
        if (LastRun is not { } done || done.Start != run.Start)
        {
            return;
        }
        var ran = string.Format(CultureInfo.CurrentCulture, Strings.TestsFinishedRan, Span(Math.Floor(done.Total.TotalSeconds)));
        await AddNotesAsync(done.Start, string.Join("\n", done.Lines.Prepend(ran)));
    }

    private async Task AddNotesAsync(DateTimeOffset start, string? found)
    {
        if (AskNotes is not { } ask || await ask(found) is not { Length: > 0 } notes)
        {
            return;
        }
        var line = string.Format(CultureInfo.CurrentCulture, Strings.TestsNotesLine, notes.Trim());
        Note(line);
        // The camera's result may have been added while the notes were written.
        if (LastRun is { } latest && latest.Start == start)
        {
            LastRun = latest with { Lines = [.. latest.Lines, line] };
        }
    }

    /// <summary>Ends the run, such as when the person leaves its page and has said so.</summary>
    internal void Stop()
    {
        audioRun?.Cancel();
        audioRun = null;
        ticker?.Dispose();
        ticker = null;
        if (!testRunning)
        {
            awake?.Dispose();
            awake = null;
        }
        LastRun = Finished();
        IsRunning = false;
        // An end time that has been reached is used up: the fields go back to the minutes.
        if (targetEnd != null && deadline is { } reached && clock.GetUtcNow() >= reached)
        {
            targetEnd = null;
        }
        RefreshTarget();
        TimeLeft = "";
        ElapsedText = string.Format(CultureInfo.CurrentCulture, Strings.TestsStopped, Elapsed());
        var stoppedText = string.Format(CultureInfo.CurrentCulture, Strings.DidTestsStopped, Elapsed());
        Note(stoppedText);
        Notify();
        Did?.Invoke(stoppedText);
    }

    // What the run found, for the PDF: the audio and camera rounds, the latest speed of each drive, the reconnects.
    private TestRun Finished()
    {
        var lines = new List<string>(runLines);
        lines.AddRange(SpeedRows.Where(row => !row.IsHub && row.NowText.Length > 0).Select(row => $"{row.Name}: {row.NowText}"));
        lines.AddRange(ReconnectRows.Select(row => $"{row.Name} {row.Text}"));
        return new TestRun(started, clock.GetUtcNow(), Target.Describe(), lines, CurrentFingerprint(), RoomName?.Invoke());
    }

    /// <summary>One step of a run: the time, and with Speed ticked, the counters of every drive and adapter.</summary>
    public async Task Sample()
    {
        if (!running)
        {
            return;
        }
        if (deadline is { } end && clock.GetUtcNow() >= end)
        {
            Stop();
            _ = FinishedByTimeAsync();
            return;
        }
        ShowTimes();
        if (speed)
        {
            await Network.SampleAsync();
        }
        if (!speed || Reader is not { } reader || sampling)
        {
            return;
        }
        sampling = true;
        try
        {
            var ids = Nodes(snapshot().Tree).Where(node => node.Kind is UsbNodeKind.Device or UsbNodeKind.Hub)
                .Select(node => node.Id).ToHashSet();
            // Off the UI thread: a slow drive must not stall the window.
            var sources = await Task.Run(() => reader.Read(ids));
            if (!running)
            {
                return;
            }
            foreach (var source in sources)
            {
                history.Record(source.SourceId, source.NodeId, source.Counters);
            }
            readings++;
            var now = snapshot();
            var names = Nodes(now.Tree).GroupBy(node => node.Id).ToDictionary(group => group.Key, group => group.First().Name);
            foreach (var node in sources.Select(source => source.NodeId).Distinct().Where(found.Add))
            {
                Note(string.Format(CultureInfo.CurrentCulture, Strings.TestsFoundCounters, names.GetValueOrDefault(node, node)));
            }
            UpdateSpeed(now);
            UpdateNotMeasured(now);
            foreach (var row in SpeedRows.Where(row => !row.IsHub && row.Rates.Count > 0
                && (row.Rates[^1].ReadPerSecond > 0 || row.Rates[^1].WrittenPerSecond > 0)))
            {
                Note(string.Format(CultureInfo.CurrentCulture, Strings.TestsLogSpeed, row.Name,
                    Rate(row.Rates[^1].ReadPerSecond), Rate(row.Rates[^1].WrittenPerSecond)));
            }
        }
        finally
        {
            sampling = false;
        }
    }

    /// <summary>
    /// A batch of USB changes, with the tree as it was before them, so an unplugged device still has its name.
    /// </summary>
    public void Changed(IReadOnlyList<UsbChange> changes, IReadOnlyList<UsbNode> before)
    {
        if (!running || !reconnectsTicked)
        {
            return;
        }
        var now = snapshot();
        // The USB 2 half of a hub shown as one counts as the hub, as in Speed: by the USB 3 half's id and name.
        var shownAs = now.OtherHalves.ToDictionary(pair => pair.Value.Hub.Id, pair => pair.Key);
        var names = Nodes(now.Tree).Concat(Nodes(before)).GroupBy(node => node.Id).ToDictionary(group => group.Key, group => group.First().Name);
        // Both halves of one hub in the same batch count once for each kind of change.
        var counted = new HashSet<(string, UsbChangeKind)>();
        foreach (var change in changes.Where(change => change.Kind is UsbChangeKind.Added or UsbChangeKind.Removed or UsbChangeKind.Reconnected))
        {
            // What was on the port, a dock's devices included.
            var devices = change.Kind == UsbChangeKind.Removed
                ? Find(before, change.Node.Id)?.Children ?? []
                : change.Node.Children;
            // A controller that came or went has root hubs below it: those are the computer's own ports, not devices.
            foreach (var device in Nodes(devices).Where(node => node.Kind is UsbNodeKind.Device or UsbNodeKind.Hub
                && !(change.Node.Kind == UsbNodeKind.Controller && change.Node.Children.Contains(node))))
            {
                var id = shownAs.GetValueOrDefault(device.Id, device.Id);
                if (!counted.Add((id, change.Kind)))
                {
                    continue;
                }
                if (!reconnects.TryGetValue(id, out var row))
                {
                    row = reconnects[id] = new ReconnectRow(names.GetValueOrDefault(id, device.Name));
                    ReconnectRows.Add(row);
                }
                row.Count(change.Kind);
                var name = names.GetValueOrDefault(id, device.Name);
                Note(change.Kind switch
                {
                    UsbChangeKind.Added => string.Format(CultureInfo.CurrentCulture, Strings.TestsLogPlugged, name),
                    UsbChangeKind.Removed => string.Format(CultureInfo.CurrentCulture, Strings.TestsLogUnplugged, name),
                    _ => string.Format(CultureInfo.CurrentCulture, Strings.TestsLogReconnected, name),
                });
            }
        }
        Notify();
    }

    // Every USB device without counters, once a reading is in: named, so nothing unmeasured looks like 0 B/s.
    private void UpdateNotMeasured(TestsSnapshot now)
    {
        var names = Nodes(now.Tree).Where(node => node.Kind == UsbNodeKind.Device && !found.Contains(node.Id))
            .Select(node => node.Name).ToList();
        if (!names.SequenceEqual(NotMeasured))
        {
            NotMeasured.Clear();
            foreach (var name in names)
            {
                NotMeasured.Add(name);
            }
        }
        OnPropertyChanged(nameof(HasNotMeasured));
    }

    private void UpdateSpeed(TestsSnapshot now)
    {
        var rows = new List<(string Id, string Name, bool IsHub, IReadOnlyList<ThroughputRate> Rates, UsbLinkSpeed? Link)>();
        var halves = now.OtherHalves.Values.Select(half => half.Hub.Id).ToHashSet();
        foreach (var node in Nodes(now.Tree))
        {
            if (node.Kind == UsbNodeKind.Device && history.Rates(node.Id) is { Count: > 0 } rates)
            {
                rows.Add((node.Id, node.Name, false, rates, node.LinkSpeed));
            }
        }
        // A hub or dock: the sum below it, both halves of a USB 3 hub together. Root hubs are the computer's own ports.
        foreach (var hub in Nodes(now.Tree).Where(node => node.Kind == UsbNodeKind.Hub && !halves.Contains(node.Id) && !IsRootHub(now.Tree, node)))
        {
            var merged = now.OtherHalves.TryGetValue(hub.Id, out var half) ? hub with { Children = [.. hub.Children, .. half.Hub.Children] } : hub;
            if (history.HubSum(merged) is { Count: > 0 } sum)
            {
                rows.Add((hub.Id, hub.Name, true, sum, hub.LinkSpeed));
            }
        }
        var keep = rows.Select(row => row.Id).ToHashSet();
        foreach (var gone in SpeedRows.Where(row => !keep.Contains(row.Id)).ToList())
        {
            SpeedRows.Remove(gone);
        }
        for (var i = 0; i < rows.Count; i++)
        {
            var (id, name, isHub, rates, link) = rows[i];
            var row = SpeedRows.FirstOrDefault(each => each.Id == id);
            if (row == null)
            {
                row = new SpeedRow(id, isHub);
                SpeedRows.Insert(Math.Min(i, SpeedRows.Count), row);
            }
            else if (SpeedRows.IndexOf(row) != i)
            {
                SpeedRows.Move(SpeedRows.IndexOf(row), i);
            }
            row.Update(name, rates, link);
        }
        Notify();
    }

    private void Notify()
    {
        OnPropertyChanged(nameof(HasSpeedResults));
        OnPropertyChanged(nameof(HasNotMeasured));
        OnPropertyChanged(nameof(ShowsMeasuring));
        OnPropertyChanged(nameof(ShowsNoSpeed));
        OnPropertyChanged(nameof(ShowsSpeedUnavailable));
        OnPropertyChanged(nameof(ShowsReconnects));
        OnPropertyChanged(nameof(ShowsNoReconnects));
        OnPropertyChanged(nameof(ShowsReconnectsUnavailable));
        OnPropertyChanged(nameof(ShowsStoppedEarly));
    }

    private string Elapsed() => Span(ElapsedSeconds());

    private static bool IsRootHub(IReadOnlyList<UsbNode> tree, UsbNode hub) =>
        tree.Any(controller => controller.Kind == UsbNodeKind.Controller && controller.Children.Any(child => child.Id == hub.Id));

    // The link speed of the connected device whose name holds (or is held by) <paramref name="name"/>, for the camera's bandwidth (#922).
    private UsbLinkSpeed? LinkOf(string name) =>
        Nodes(snapshot().Tree).Where(node => node.Kind == UsbNodeKind.Device && node.LinkSpeed != null && node.Name.Length > 0
            && (node.Name.Contains(name, StringComparison.OrdinalIgnoreCase) || name.Contains(node.Name, StringComparison.OrdinalIgnoreCase)))
            .Select(node => node.LinkSpeed).FirstOrDefault();

    private static IEnumerable<UsbNode> Nodes(IEnumerable<UsbNode> nodes) =>
        nodes.SelectMany(node => Nodes(node.Children).Prepend(node));

    private static UsbNode? Find(IEnumerable<UsbNode> nodes, string id) => Nodes(nodes).FirstOrDefault(node => node.Id == id);

    /// <summary>Bytes per second in words: "412 MB/s", "38 kB/s", "0 B/s" (decimal units, as drives are sold).</summary>
    public static string Rate(double bytesPerSecond) => bytesPerSecond switch
    {
        >= 1e9 => string.Format(CultureInfo.CurrentCulture, "{0:0.0} GB/s", bytesPerSecond / 1e9),
        >= 1e6 => string.Format(CultureInfo.CurrentCulture, "{0:0} MB/s", bytesPerSecond / 1e6),
        >= 1e3 => string.Format(CultureInfo.CurrentCulture, "{0:0} kB/s", bytesPerSecond / 1e3),
        _ => string.Format(CultureInfo.CurrentCulture, "{0:0} B/s", bytesPerSecond),
    };
}

/// <summary>One chart in the Speed results: a drive or adapter, or the sum on a hub or dock.</summary>
public sealed class SpeedRow(string id, bool isHub) : ObservableObject
{
    private string name = "";
    private IReadOnlyList<ThroughputRate> rates = [];
    private double? link;

    public string Id { get; } = id;

    public bool IsHub { get; } = isHub;

    /// <summary>The device's name, or "HUB Genesys (sum)" for a hub.</summary>
    public string Name
    {
        get => name;
        private set => SetField(ref name, value);
    }

    /// <summary>Rates per second within the window, oldest first.</summary>
    public IReadOnlyList<ThroughputRate> Rates
    {
        get => rates;
        private set => SetField(ref rates, value);
    }

    /// <summary>The link's signalling rate in bytes per second, for the line on the chart; null when unknown.</summary>
    public double? Link => link;

    /// <summary>"Read 412 MB/s · Write 38 MB/s · Link 5 Gbps", for the last second.</summary>
    public string NowText => Rates.Count == 0 ? "" : string.Format(CultureInfo.CurrentCulture, Strings.TestsSpeedNow,
        TestsViewModel.Rate(Rates[^1].ReadPerSecond), TestsViewModel.Rate(Rates[^1].WrittenPerSecond))
        + (LinkText(linkSpeed) is { } text ? " · " + string.Format(CultureInfo.CurrentCulture, Strings.TestsLink, text) : "");

    private UsbLinkSpeed? linkSpeed;

    private static string? LinkText(UsbLinkSpeed? speed) => speed switch
    {
        UsbLinkSpeed.Low => Strings.LinkSpeedLow,
        UsbLinkSpeed.Full => Strings.LinkSpeedFull,
        UsbLinkSpeed.High => Strings.LinkSpeedHigh,
        UsbLinkSpeed.Super => Strings.LinkSpeedSuper,
        UsbLinkSpeed.SuperPlus => Strings.LinkSpeedSuperPlus,
        _ => null,
    };

    internal void Update(string nodeName, IReadOnlyList<ThroughputRate> latest, UsbLinkSpeed? speed)
    {
        Name = IsHub ? string.Format(CultureInfo.CurrentCulture, Strings.TestsHubSum, nodeName) : nodeName;
        link = ThroughputHistory.SignallingRate(speed)?.BytesPerSecond;
        linkSpeed = speed;
        Rates = latest;
        OnPropertyChanged(nameof(Link));
        OnPropertyChanged(nameof(NowText));
    }
}

/// <summary>One device in the Reconnects results.</summary>
public sealed class ReconnectRow(string name) : ObservableObject
{
    private int plugged;
    private int unplugged;
    private int reconnected;

    public string Name { get; } = name;

    /// <summary>"1 plugged in, 2 unplugged, 3 reconnected", only what happened.</summary>
    public string Text => string.Join(", ", new[]
    {
        plugged > 0 ? string.Format(CultureInfo.CurrentCulture, Strings.TestsPlugged, plugged) : null,
        unplugged > 0 ? string.Format(CultureInfo.CurrentCulture, Strings.TestsUnplugged, unplugged) : null,
        reconnected > 0 ? string.Format(CultureInfo.CurrentCulture, Strings.TestsReconnected, reconnected) : null,
    }.OfType<string>());

    internal void Count(UsbChangeKind kind)
    {
        switch (kind)
        {
            case UsbChangeKind.Added:
                plugged++;
                break;
            case UsbChangeKind.Removed:
                unplugged++;
                break;
            case UsbChangeKind.Reconnected:
                reconnected++;
                break;
            default:
                return;
        }
        OnPropertyChanged(nameof(Text));
    }
}

/// <summary>A drive with its checkbox in the Speed test.</summary>
public sealed class DriveChoice(TestDrive drive, bool isChecked, Action changed) : ObservableObject
{
    private bool isChecked = isChecked;

    public TestDrive Drive { get; } = drive;

    /// <summary>"SanDisk · 100 GB free of 128 GB".</summary>
    public string Text => string.Format(CultureInfo.CurrentCulture, Strings.TestSpeedDrive, Drive.Name,
        Math.Round(Drive.FreeBytes / 1e9), Math.Round(Drive.TotalBytes / 1e9));

    public bool IsChecked
    {
        get => isChecked;
        set
        {
            if (SetField(ref isChecked, value))
            {
                changed();
            }
        }
    }
}

/// <summary>One drive's line in the Speed test results.</summary>
public sealed class SpeedTestRow(string name) : ObservableObject
{
    private string status = Strings.TestSpeedWaiting;

    public string Name { get; } = name;

    /// <summary>What it is doing now, the verdict when done, or why it could not run.</summary>
    public string Status
    {
        get => status;
        set => SetField(ref status, value);
    }

    public string Write { get; private set; } = "";

    public string Read { get; private set; } = "";

    public string Medium { get; private set; } = "";

    public string Tiny { get; private set; } = "";

    public bool HasNumbers { get; private set; }

    internal void Finish(SpeedTestResult result, string verdict)
    {
        Write = TestsViewModel.Rate(result.WriteBytesPerSecond);
        Read = TestsViewModel.Rate(result.ReadBytesPerSecond);
        Medium = TestsViewModel.Rate(result.MediumBytesPerSecond);
        Tiny = TestsViewModel.Rate(result.TinyBytesPerSecond);
        HasNumbers = true;
        OnPropertyChanged(nameof(Write));
        OnPropertyChanged(nameof(Read));
        OnPropertyChanged(nameof(Medium));
        OnPropertyChanged(nameof(Tiny));
        OnPropertyChanged(nameof(HasNumbers));
        Status = verdict;
    }
}
