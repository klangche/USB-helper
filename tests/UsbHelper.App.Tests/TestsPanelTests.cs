using Avalonia;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.AvTest;
using UsbHelper.Core.Detection;
using UsbHelper.Core.Throughput;
using UsbHelper.Core.Topology;

namespace UsbHelper.App.Tests;

/// <summary>The Tests panel (#587): ticks, Start and Stop, Speed and Reconnects. Facts only.</summary>
public class TestsPanelTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;

        public void Advance(double seconds) => Now = Now.AddSeconds(seconds);
    }

    private sealed class Reader : IThroughputReader
    {
        public long Read { get; set; }

        public int Calls { get; private set; }

        public IReadOnlySet<string>? Asked { get; private set; }

        IReadOnlyList<ThroughputSource> IThroughputReader.Read(IReadOnlySet<string> nodeIds)
        {
            Calls++;
            Asked = nodeIds;
            return nodeIds.Contains("DISK") ? [new ThroughputSource(@"\\disk0", "DISK", new ThroughputCounters(Read, Read / 2, 0))] : [];
        }
    }

    private static UsbNode Port(string id, UsbNode? on = null) => new(id, UsbNodeKind.Port, id, on == null ? [] : [on]);

    // A controller, its root hub, a dock (hub) with a drive on it.
    private static readonly UsbNode Disk = new("DISK", UsbNodeKind.Device, "Samsung T7", []) { LinkSpeed = UsbLinkSpeed.Super };
    private static readonly UsbNode Dock = new("DOCK", UsbNodeKind.Hub, "HUB Genesys USB 3.0", [Port("DOCK|1", Disk)]) { LinkSpeed = UsbLinkSpeed.Super };
    private static readonly IReadOnlyList<UsbNode> Tree =
        [new UsbNode("C1", UsbNodeKind.Controller, "Controller", [new UsbNode("ROOT", UsbNodeKind.Hub, "Root", [Port("ROOT|1", Dock)])])];

    // Speed starts unticked, so the helper ticks it: most of these tests are about a run with Speed on.
    private static (TestsViewModel Tests, Clock Clock, Reader Reader) NewPanel(bool speedTicked = true)
    {
        var clock = new Clock();
        var reader = new Reader();
        var tests = new TestsViewModel(() => new TestsSnapshot(Tree, new Dictionary<string, HubHalf>()), clock) { Reader = reader };
        tests.Speed = speedTicked;
        return (tests, clock, reader);
    }

    [Fact]
    public void Switching_to_Preview_stops_a_running_test()
    {
        var tests = new TestsViewModel(() => new TestsSnapshot([], new Dictionary<string, HubHalf>())) { DriveLister = () => [] };
        tests.Speed = true;
        tests.StartCommand.Execute(null);
        Assert.True(tests.IsRunning);
        tests.ShowView("Preview");
        Assert.False(tests.IsRunning);
        Assert.NotNull(tests.LastRun);
    }

    [Fact]
    public void SpeedStartsUntickedAndNothingRunsOrReadsBeforeStart()
    {
        var (tests, _, reader) = NewPanel(speedTicked: false);

        Assert.False(tests.Speed);
        Assert.True(tests.Reconnects);
        Assert.False(tests.IsRunning);
        Assert.True(tests.StartCommand.CanExecute(null));
        Assert.False(tests.StopCommand.CanExecute(null));
        Assert.Equal(0, reader.Calls);
    }

    [Fact]
    public async Task RunningAndRemainingAddUpAndOnlyTimeRunningOutSaysFinished()
    {
        var (tests, clock, _) = NewPanel();
        var popups = new List<string?>();
        tests.AskNotes = found =>
        {
            popups.Add(found);
            return Task.FromResult<string?>(null);
        };
        tests.TargetMinutes = 2;
        tests.StartCommand.Execute(null);
        clock.Advance(41.7);
        await tests.Sample();
        Assert.Equal(("Running 0:41", "Remaining 1:19"), (tests.ElapsedText, tests.RemainingText));

        clock.Advance(80);
        await tests.Sample();
        Assert.Equal("", tests.RemainingText);
        Assert.Contains("2:01", Assert.Single(popups), StringComparison.Ordinal);

        // Stopped by hand: the notes popup as before, and no word of being finished.
        tests.StartCommand.Execute(null);
        tests.StopCommand.Execute(null);
        Assert.Null(popups[^1]);

        tests.TargetMinutes = null;
        tests.StartCommand.Execute(null);
        Assert.Equal("", tests.RemainingText);
    }

    // #1266: both fields always show; the one not set follows the other, and Reset gives 15 minutes back.
    [Fact]
    public void MinutesAndEndTimeFollowEachOther()
    {
        var (tests, clock, _) = NewPanel();
        var now = clock.GetLocalNow().TimeOfDay;
        Assert.Equal(15, tests.TargetMinutes);
        Assert.False(tests.ResetTargetCommand.CanExecute(null));

        tests.TargetMinutes = 30;
        var end = now.Add(TimeSpan.FromMinutes(30));
        Assert.Equal((end.Hours, end.Minutes), (tests.EndHour, tests.EndMinute));

        // An end time set by hand: the minutes count down to it, and one already passed is tomorrow's.
        var picked = TimeSpan.FromHours((now.Hours + 2) % 24);
        tests.EndHour = picked.Hours;
        tests.EndMinute = 0;
        var before = tests.TargetMinutes!.Value;
        clock.Advance(600);
        Assert.Equal(before - 10, tests.TargetMinutes);
        Assert.Equal(TestTargetKind.EndAt, tests.Target.Kind);

        tests.ResetTargetCommand.Execute(null);
        Assert.Equal((15, TestTargetKind.Minutes), (tests.TargetMinutes, tests.Target.Kind));

        tests.TargetMinutes = null;
        Assert.Equal("–", tests.TargetEndText);
        Assert.Equal(TestTarget.None, tests.Target);
    }

    [Fact]
    public void TheFieldsStandStillWhileATestRuns()
    {
        var (tests, clock, _) = NewPanel();
        tests.StartCommand.Execute(null);
        var shown = tests.TargetEndText;
        clock.Advance(180);
        Assert.Equal((15, shown), (tests.TargetMinutes, tests.TargetEndText));
        Assert.False(tests.ResetTargetCommand.CanExecute(null));
    }

    // #901: a run with a target stops by itself at the deadline and is kept, with its total time, for the report.
    [Fact]
    public async Task ARunWithAMinutesTargetStopsAtTheDeadlineAndIsKept()
    {
        var (tests, clock, _) = NewPanel();
        tests.RoomName = () => "Room 1";
        tests.TargetMinutes = 2;
        tests.StartCommand.Execute(null);
        await tests.Sample();
        clock.Advance(121);
        await tests.Sample();

        Assert.False(tests.IsRunning);
        Assert.NotNull(tests.LastRun);
        Assert.Equal("2 min", tests.LastRun.Target);
        Assert.Equal(TimeSpan.FromSeconds(121), tests.LastRun.Total);
        Assert.Equal(tests.CurrentFingerprint(), tests.LastRun.Fingerprint);
        tests.ClearCommand.Execute(null);
        Assert.Null(tests.LastRun);
    }

    // #714: starting and stopping are user actions, for the log and the aliveness strip; the window's own opening and
    // closing is reported by its title, as every dialog's.
    [Fact]
    public void StartAndStopAreReportedAsUserActions()
    {
        var (tests, clock, _) = NewPanel();
        var did = new List<string>();
        tests.Did = did.Add;

        tests.Reconnects = false;
        tests.StartCommand.Execute(null);
        clock.Advance(65);
        tests.StopCommand.Execute(null);

        Assert.Equal(["Tests started: Speed", "Tests stopped after 1:05"], did);
    }

    // Stop asks for notes and puts them in the run for the report.
    [Fact]
    public void Stopping_asks_for_notes_that_go_into_the_report()
    {
        var (tests, clock, _) = NewPanel();
        tests.AskNotes = _ => Task.FromResult<string?>("lagging sound");
        tests.Reconnects = false;
        tests.StartCommand.Execute(null);
        clock.Advance(5);
        tests.StopCommand.Execute(null);

        Assert.Contains("Notes: lagging sound", tests.LastRun!.Lines);
    }

    // #715: the live log shows what the tests see: start, counters found, every second a device moves data, plugs and stop.
    [Fact]
    public async Task TheLiveLogShowsWhatTheTestsSee()
    {
        var (tests, clock, reader) = NewPanel();
        tests.StartCommand.Execute(null);
        await tests.Sample();
        clock.Advance(1);
        reader.Read = 400_000_000;
        await tests.Sample();
        clock.Advance(1);
        await tests.Sample(); // nothing moved this second: no line
        tests.Changed([new UsbChange(UsbChangeKind.Removed, "DOCK", Port("DOCK|1"))], Tree);
        tests.StopCommand.Execute(null);

        Assert.Equal(
        [
            "Tests started: Speed, Reconnects",
            "Samsung T7: traffic counters found",
            "Samsung T7: read 400 MB/s, write 200 MB/s",
            "Samsung T7 unplugged",
            "Tests stopped after 0:02",
        ], tests.LiveLog.Select(line => line[10..]));
        Assert.Matches(@"^\d\d:\d\d:\d\d  ", tests.LiveLog[0]);
    }

    // #715: honest states: measuring until two readings are in, and a device without counters is named, never 0 B/s.
    [Fact]
    public async Task SpeedSaysMeasuringFirstAndNamesWhatItCannotMeasure()
    {
        var mouse = new UsbNode("MOUSE", UsbNodeKind.Device, "Logitech mouse", []);
        var tree = new[] { new UsbNode("C1", UsbNodeKind.Controller, "Controller",
            [new UsbNode("ROOT", UsbNodeKind.Hub, "Root", [Port("ROOT|1", Dock), Port("ROOT|2", mouse)])]) };
        var clock = new Clock();
        var reader = new Reader();
        var tests = new TestsViewModel(() => new TestsSnapshot(tree, new Dictionary<string, HubHalf>()), clock) { Reader = reader, Speed = true };

        tests.StartCommand.Execute(null);
        await tests.Sample();
        Assert.True(tests.ShowsMeasuring);
        Assert.False(tests.ShowsNoSpeed);
        Assert.Equal(["Logitech mouse"], tests.NotMeasured);
        Assert.True(tests.HasNotMeasured);

        clock.Advance(1);
        await tests.Sample();
        Assert.False(tests.ShowsMeasuring);
        Assert.DoesNotContain(tests.SpeedRows, row => row.Id == "MOUSE");
    }

    // #715: a system without counters says so; it never shows an empty or zero result as if measured.
    [Fact]
    public void WithoutCountersSpeedSaysItIsUnavailable()
    {
        var tests = new TestsViewModel(() => new TestsSnapshot(Tree, new Dictionary<string, HubHalf>()), new Clock()) { Speed = true };

        tests.StartCommand.Execute(null);

        Assert.True(tests.ShowsSpeedUnavailable);
        Assert.False(tests.ShowsNoSpeed);
        Assert.False(tests.ShowsMeasuring);
        Assert.Contains(tests.LiveLog, line => line.EndsWith("this system gives no traffic counters, so nothing is measured.", StringComparison.Ordinal));
    }

    // #715: stopped before two readings, it says no speed was measured, not "Measuring".
    [Fact]
    public async Task StoppedBeforeTwoReadingsSaysNoSpeedWasMeasured()
    {
        var (tests, _, _) = NewPanel();
        tests.StartCommand.Execute(null);
        await tests.Sample();
        Assert.True(tests.ShowsMeasuring);

        tests.StopCommand.Execute(null);

        Assert.False(tests.ShowsMeasuring);
        Assert.True(tests.ShowsStoppedEarly);
        Assert.False(tests.ShowsNoSpeed);
    }

    // #715: without USB detection, Reconnects says it cannot watch instead of "nothing plugged".
    [Fact]
    public void WithoutDetectionReconnectsSaysItCannotWatch()
    {
        var (tests, _, _) = NewPanel();
        tests.DetectionAvailable = false;

        tests.StartCommand.Execute(null);

        Assert.True(tests.ShowsReconnectsUnavailable);
        Assert.False(tests.ShowsNoReconnects);
        Assert.Contains(tests.LiveLog, line => line.EndsWith("USB changes cannot be followed on this system, so nothing is counted.", StringComparison.Ordinal));
    }

    // #715: a device whose counters appear later (a drive that mounts mid-run) leaves "Not measured".
    [Fact]
    public async Task ADeviceLeavesNotMeasuredWhenItsCountersAppear()
    {
        var reader = new LateReader();
        var tests = new TestsViewModel(() => new TestsSnapshot(Tree, new Dictionary<string, HubHalf>()), new Clock()) { Reader = reader, Speed = true };
        tests.StartCommand.Execute(null);
        await tests.Sample();
        Assert.Equal(["Samsung T7"], tests.NotMeasured);

        reader.Ready = true;
        await tests.Sample();

        Assert.Empty(tests.NotMeasured);
        Assert.False(tests.HasNotMeasured);
    }

    private sealed class LateReader : IThroughputReader
    {
        public bool Ready { get; set; }

        IReadOnlyList<ThroughputSource> IThroughputReader.Read(IReadOnlySet<string> nodeIds) =>
            Ready ? [new ThroughputSource("disk", "DISK", new ThroughputCounters(0, 0, 0))] : [];
    }

    // #715: plugs and reconnects are live log lines; the log keeps the last LiveLogLength lines.
    [Fact]
    public void TheLiveLogNamesPlugsAndKeepsTheNewestLines()
    {
        var (tests, _, _) = NewPanel();
        tests.Speed = false;
        tests.StartCommand.Execute(null);
        tests.Changed([new UsbChange(UsbChangeKind.Added, "DOCK", Port("DOCK|1", Disk))], Tree);
        tests.Changed([new UsbChange(UsbChangeKind.Reconnected, "DOCK", Port("DOCK|1", Disk))], Tree);
        Assert.EndsWith("Samsung T7 plugged in", tests.LiveLog[^2], StringComparison.Ordinal);
        Assert.EndsWith("Samsung T7 reconnected", tests.LiveLog[^1], StringComparison.Ordinal);

        for (var i = 0; i < TestsViewModel.LiveLogLength; i++)
        {
            tests.Changed([new UsbChange(UsbChangeKind.Reconnected, "DOCK", Port("DOCK|1", Disk))], Tree);
        }

        Assert.Equal(TestsViewModel.LiveLogLength, tests.LiveLog.Count);
        Assert.DoesNotContain(tests.LiveLog, line => line.EndsWith("plugged in", StringComparison.Ordinal));
    }

    // #715: the main window's button shows a run that goes on behind a closed window.
    [Fact]
    public void TheButtonShowsARunningTest()
    {
        var (tests, _, _) = NewPanel();
        Assert.Equal("Tests", tests.ButtonText);

        tests.StartCommand.Execute(null);
        Assert.Equal("Tests · Running 0:00", tests.ButtonText);

        tests.StopCommand.Execute(null);
        Assert.Equal("Tests", tests.ButtonText);
    }

    // #715: tests chosen but not built yet are listed as coming, so nothing is hidden and nothing pretends to run.
    [Fact]
    public void UnbuiltTestsAreListedAsComing()
    {
        Assert.All(TestsViewModel.ComingTests, name => Assert.EndsWith("(coming)", name, StringComparison.Ordinal));
        Assert.Single(TestsViewModel.ComingTests);
    }

    [Fact]
    public void StartNeedsATick()
    {
        var (tests, _, _) = NewPanel();

        tests.Speed = false;
        tests.Reconnects = false;

        Assert.False(tests.StartCommand.CanExecute(null));
    }

    [Fact]
    public async Task SpeedShowsTheDriveAndTheSumOnItsDockButNotTheRootHub()
    {
        var (tests, clock, reader) = NewPanel();
        tests.StartCommand.Execute(null);

        await tests.Sample();
        clock.Advance(1);
        reader.Read = 400_000_000;
        await tests.Sample();

        Assert.Equal(["DISK", "DOCK"], tests.SpeedRows.Select(row => row.Id));
        var disk = tests.SpeedRows[0];
        Assert.Equal("Samsung T7", disk.Name);
        Assert.Equal(400e6, disk.Rates[^1].ReadPerSecond);
        Assert.Equal(5e9 / 8, disk.Link);
        Assert.Equal("Read 400 MB/s · Write 200 MB/s · Link 5 Gbps (signalling rate, not usable speed)", disk.NowText);
        Assert.Equal("HUB Genesys USB 3.0 (sum of the drives and adapters below)", tests.SpeedRows[1].Name);
        Assert.Contains("DISK", reader.Asked!);
        Assert.True(tests.HasSpeedResults);
    }

    [Fact]
    public async Task StopEndsReadingAndKeepsTheResults()
    {
        var (tests, clock, reader) = NewPanel();
        tests.StartCommand.Execute(null);
        await tests.Sample();
        clock.Advance(1);
        reader.Read = 1_000;
        await tests.Sample();
        clock.Advance(4);

        tests.StopCommand.Execute(null);
        var calls = reader.Calls;
        await tests.Sample();

        Assert.False(tests.IsRunning);
        Assert.Equal(calls, reader.Calls);
        Assert.Single(tests.SpeedRows, row => row.Id == "DISK");
        Assert.Equal("Stopped after 0:05", tests.ElapsedText);
    }

    [Fact]
    public async Task SpeedUntickedReadsNothing()
    {
        var (tests, _, reader) = NewPanel();
        tests.Speed = false;
        tests.StartCommand.Execute(null);

        await tests.Sample();

        Assert.Equal(0, reader.Calls);
        Assert.False(tests.ShowsNoSpeed);
    }

    [Fact]
    public void ReconnectsCountsPerDeviceOnlyWhileRunning()
    {
        var (tests, _, _) = NewPanel();
        var unplug = new UsbChange(UsbChangeKind.Removed, "DOCK", Port("DOCK|1"));
        tests.Changed([unplug], Tree);
        Assert.Empty(tests.ReconnectRows);

        tests.StartCommand.Execute(null);
        Assert.True(tests.ShowsNoReconnects);
        tests.Changed([unplug], Tree);
        tests.Changed([new UsbChange(UsbChangeKind.Added, "DOCK", Port("DOCK|1", Disk))], Tree);
        tests.Changed([new UsbChange(UsbChangeKind.Reconnected, "DOCK", Port("DOCK|1", Disk))], Tree);
        tests.Changed([new UsbChange(UsbChangeKind.Changed, "DOCK", Port("DOCK|1", Disk))], Tree);

        var row = Assert.Single(tests.ReconnectRows);
        Assert.Equal("Samsung T7", row.Name);
        Assert.Equal("1 plugged in, 1 unplugged, 1 reconnected", row.Text);
        Assert.False(tests.ShowsNoReconnects);
    }

    [Fact]
    public void UnpluggingADockCountsEveryDeviceOnIt()
    {
        var (tests, _, _) = NewPanel();
        tests.StartCommand.Execute(null);

        tests.Changed([new UsbChange(UsbChangeKind.Removed, "ROOT", Port("ROOT|1"))], Tree);

        Assert.Equal(["HUB Genesys USB 3.0", "Samsung T7"], tests.ReconnectRows.Select(row => row.Name));
    }

    // A USB 3 dock is two hubs; the tree shows them as one (#370), and so do Speed and Reconnects.
    private static readonly UsbNode Disk2 = new("DISK2", UsbNodeKind.Device, "Old stick", []) { LinkSpeed = UsbLinkSpeed.High };
    private static readonly UsbNode Dock3 = new("DOCK3", UsbNodeKind.Hub, "HUB Genesys USB 3.0", [Port("DOCK3|1", Disk)]);
    private static readonly UsbNode Dock2 = new("DOCK2", UsbNodeKind.Hub, "HUB Genesys USB 2.0", [Port("DOCK2|2", Disk2)]);
    private static readonly IReadOnlyList<UsbNode> SplitTree =
    [
        new UsbNode("C1", UsbNodeKind.Controller, "Controller", [new UsbNode("ROOT", UsbNodeKind.Hub, "Root", [Port("ROOT|1", Dock3), Port("ROOT|2", Dock2)])]),
    ];

    private sealed class TwoDisks : IThroughputReader
    {
        public long Bytes { get; set; }

        public IReadOnlyList<ThroughputSource> Read(IReadOnlySet<string> nodeIds) =>
            [new ThroughputSource("a", "DISK", new ThroughputCounters(Bytes, 0, 0)), new ThroughputSource("b", "DISK2", new ThroughputCounters(Bytes, 0, 0))];
    }

    private static TestsViewModel SplitPanel(Clock clock, IThroughputReader reader) =>
        new(() => new TestsSnapshot(SplitTree, new Dictionary<string, HubHalf> { ["DOCK3"] = new(Dock2, "ROOT|2") }), clock) { Reader = reader, Speed = true };

    [Fact]
    public async Task BothHalvesOfAUsb3DockMakeOneSum()
    {
        var clock = new Clock();
        var reader = new TwoDisks();
        var tests = SplitPanel(clock, reader);
        tests.StartCommand.Execute(null);
        await tests.Sample();
        clock.Advance(1);
        reader.Bytes = 1_000;
        await tests.Sample();

        var sum = Assert.Single(tests.SpeedRows, row => row.IsHub);
        Assert.Equal("DOCK3", sum.Id);
        Assert.Equal(2_000, sum.Rates[^1].ReadPerSecond);
    }

    [Fact]
    public void UnpluggingAUsb3DockCountsItOnce()
    {
        var tests = SplitPanel(new Clock(), new TwoDisks());
        tests.StartCommand.Execute(null);

        tests.Changed([new UsbChange(UsbChangeKind.Removed, "ROOT", Port("ROOT|1")), new UsbChange(UsbChangeKind.Removed, "ROOT", Port("ROOT|2"))], SplitTree);

        Assert.Equal(["HUB Genesys USB 3.0", "Samsung T7", "Old stick"], tests.ReconnectRows.Select(row => row.Name));
        Assert.Equal("1 unplugged", tests.ReconnectRows[0].Text);
    }

    [Fact]
    public void AControllerThatComesOrGoesDoesNotCountItsRootHub()
    {
        var (tests, _, _) = NewPanel();
        tests.StartCommand.Execute(null);

        tests.Changed([new UsbChange(UsbChangeKind.Added, null, Tree[0])], []);

        Assert.DoesNotContain(tests.ReconnectRows, row => row.Name == "Root");
        Assert.Contains(tests.ReconnectRows, row => row.Name == "Samsung T7");
    }

    [Theory]
    [InlineData(0, "0 B/s")]
    [InlineData(38_000, "38 kB/s")]
    [InlineData(412_000_000, "412 MB/s")]
    [InlineData(1_250_000_000, "1.3 GB/s")]
    public void RatesReadInDecimalUnits(double bytes, string expected)
    {
        var culture = Thread.CurrentThread.CurrentCulture;
        Thread.CurrentThread.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
        try
        {
            Assert.Equal(expected, TestsViewModel.Rate(bytes));
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = culture;
        }
    }

    [Fact]
    public void TheChartPutsTheNewestSecondAtTheRightAndTheLinkAtTheTop()
    {
        var lines = new List<(Point From, Point To, ChartLine Kind)>();
        ThroughputRate[] rates = [new(100, 0, 0, 0), new(101, 50, 25, 0)];

        ThroughputChart.Draw(rates, 100, 600, 50, (from, to, kind) => lines.Add((from, to, kind)));

        var link = Assert.Single(lines, line => line.Kind == ChartLine.Link);
        Assert.Equal(1, link.From.Y);
        var read = Assert.Single(lines, line => line.Kind == ChartLine.Read);
        Assert.Equal(600, read.To.X);
        Assert.Equal(590, read.From.X);
        Assert.Equal(25, read.To.Y);
        Assert.Single(lines, line => line.Kind == ChartLine.Written);
    }

    [Fact]
    public void TheChartGrowsAboveALinkThatCarriesMore()
    {
        var lines = new List<(Point From, Point To, ChartLine Kind)>();
        ThroughputRate[] rates = [new(1, 0, 0, 0), new(2, 200, 0, 0)];

        ThroughputChart.Draw(rates, 100, 600, 50, (from, to, kind) => lines.Add((from, to, kind)));

        Assert.Equal(1, lines.Single(line => line.Kind == ChartLine.Read).To.Y);
        Assert.Equal(25, lines.Single(line => line.Kind == ChartLine.Link).From.Y);
    }

    [Fact]
    public void AGapBreaksTheChartLine()
    {
        var lines = new List<(Point From, Point To, ChartLine Kind)>();
        ThroughputRate[] rates = [new(1, 5, 5, 0), new(9, 5, 5, 0)];

        ThroughputChart.Draw(rates, null, 600, 50, (from, to, kind) => lines.Add((from, to, kind)));

        Assert.Empty(lines);
    }
}
