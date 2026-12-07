using UsbHelper.App.ViewModels;
using UsbHelper.Core.Detection;
using UsbHelper.Core.Diagnostics;

namespace UsbHelper.App.Tests;

/// <summary>The aliveness strip's state (#473): status text, last event, level and marks.</summary>
public class AlivenessTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 6, 9, 30, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private static UsbChange Change(UsbChangeKind kind) =>
        new(kind, "hub", new UsbNode("p", UsbNodeKind.Port, "port", [new UsbNode("d", UsbNodeKind.Device, "dev", [])]));

    [Fact]
    public void TheStatusFollowsTheWatcherAndTheLineGoesWithIt()
    {
        var strip = new AlivenessViewModel(new Clock());
        strip.Rated(OutcomeKind.Good, measuredProblem: false, external: 2);
        Assert.Equal("Watching", strip.StatusText);
        Assert.Equal(0.75, strip.Trace.Levels[^1].Level);

        strip.Answering = false;
        Assert.Equal("Not answering", strip.StatusText);
        Assert.Null(strip.Trace.Levels[^1].Level);

        strip.Answering = true;
        Assert.Equal(0.75, strip.Trace.Levels[^1].Level);
    }

    [Fact]
    public void TheRatingSetsTheLevel()
    {
        var strip = new AlivenessViewModel(new Clock());

        strip.Rated(OutcomeKind.PotentiallyUnstable, measuredProblem: false, external: 0);
        Assert.Equal(0.25, strip.Trace.Levels[^1].Level);
        strip.Rated(OutcomeKind.Good, measuredProblem: true, external: 1);
        Assert.Equal(-0.5, strip.Trace.Levels[^1].Level);
    }

    [Fact]
    public void EveryLogLineIsTheLastEventAndATick()
    {
        var clock = new Clock();
        var strip = new AlivenessViewModel(clock);
        Assert.Equal("", strip.LastEventText);

        strip.Logged(new LogEntry(clock.Now.AddSeconds(5), "Tree refreshed"));

        Assert.Equal("last event 09:30:05", strip.LastEventText);
        Assert.Equal([TraceMark.Tick], strip.Trace.Marks.Select(mark => mark.Mark));
    }

    [Fact]
    public void ChangesMarkTheLineOncePerKind()
    {
        var clock = new Clock();
        var strip = new AlivenessViewModel(clock);

        strip.Changed([Change(UsbChangeKind.Added), Change(UsbChangeKind.Added), Change(UsbChangeKind.Changed)]);
        clock.Now += TimeSpan.FromSeconds(1);
        strip.Changed([Change(UsbChangeKind.Removed)]);
        clock.Now += TimeSpan.FromSeconds(1);
        strip.Changed([Change(UsbChangeKind.Reconnected)]);

        Assert.Equal([TraceMark.Connect, TraceMark.Disconnect, TraceMark.Ripple], strip.Trace.Marks.Select(mark => mark.Mark));
    }

    [Fact]
    public void TheMainWindowFeedsTheStripFromTheTreeAndTheLog()
    {
        var hub = new UsbNode("root", UsbNodeKind.Hub, "root", [new UsbNode("root|port1", UsbNodeKind.Port, "Port 1", []) { PortNumber = 1 }]);
        var viewModel = new MainViewModel(null, [], new ComputerIdentity(null, null));
        viewModel.Load([new UsbNode("c", UsbNodeKind.Controller, "c", [hub])]);
        Assert.Equal(0.0, viewModel.Aliveness.Trace.Levels[^1].Level); // nothing connected

        viewModel.Apply([new UsbChange(UsbChangeKind.Added, "root",
            new UsbNode("root|port1", UsbNodeKind.Port, "Port 1", [new UsbNode("stick", UsbNodeKind.Device, "Stick", [])]) { PortNumber = 1 })]);

        Assert.Contains(TraceMark.Connect, viewModel.Aliveness.Trace.Marks.Select(mark => mark.Mark));
        Assert.NotEqual(0.0, viewModel.Aliveness.Trace.Levels[^1].Level);
        Assert.StartsWith("last event ", viewModel.Aliveness.LastEventText);
    }

    [Fact]
    public void APlugAndAnUnplugInOneBatchShowAsAConnect()
    {
        var strip = new AlivenessViewModel(new Clock());

        strip.Changed([Change(UsbChangeKind.Removed), Change(UsbChangeKind.Added)]);

        Assert.Equal([TraceMark.Connect], strip.Trace.Marks.Select(mark => mark.Mark));
    }

    [Theory]
    [InlineData(0.75, ConnectionStatus.Green)]
    [InlineData(0.25, ConnectionStatus.Orange)]
    [InlineData(0.0, ConnectionStatus.Green)]
    [InlineData(-0.5, ConnectionStatus.Red)]
    public void EachLevelHasItsColour(double level, ConnectionStatus colour) =>
        Assert.Equal(colour, AlivenessStrip.ColourOf(level));

    private static List<(Avalonia.Point From, Avalonia.Point To, ConnectionStatus? Colour)> Drawn(AlivenessTrace? trace, DateTimeOffset now)
    {
        var lines = new List<(Avalonia.Point, Avalonia.Point, ConnectionStatus?)>();
        AlivenessStrip.Draw(trace, now, 600, 48, (from, to, colour) => lines.Add((from, to, colour)));
        return lines;
    }

    [Fact]
    public void TheLineAndTheCentreLineSpanTheSameWidth()
    {
        var clock = new Clock();
        var trace = new AlivenessTrace(clock);
        trace.SetLevel(0.75);
        clock.Now += TimeSpan.FromSeconds(40);
        clock.Now += TimeSpan.FromMilliseconds(17); // off the sample grid

        var lines = Drawn(trace, clock.Now);
        var centre = lines[0];
        var line = lines.Where(drawn => drawn.Colour == ConnectionStatus.Green).ToList();

        Assert.Equal((0.0, 600.0), (centre.From.X, centre.To.X));
        Assert.True(line.Min(drawn => drawn.From.X) <= 0);
        Assert.Equal(600, line.Max(drawn => drawn.To.X));
    }

    [Fact]
    public void TheCentreLineHasATickEveryFiveSecondsThatScrolls()
    {
        var now = new DateTimeOffset(2026, 12, 6, 9, 30, 1, TimeSpan.Zero); // a tick 1 s ago, 6 s ago, ...

        var ticks = Drawn(null, now).Skip(1).Where(drawn => drawn.From.X == drawn.To.X).Select(drawn => drawn.From.X).ToList();

        Assert.Equal(6, ticks.Count);
        Assert.Equal(600 - (600 / 30.0), ticks.Max(), 6);
        Assert.All(ticks, x => Assert.InRange(x, 0, 600));
    }

    [Fact]
    public void NothingButTheCentreLineWhileTheWatcherDoesNotAnswer()
    {
        var clock = new Clock();
        var trace = new AlivenessTrace(clock);
        trace.SetLevel(null);

        Assert.All(Drawn(trace, clock.Now), drawn => Assert.Null(drawn.Colour));
    }

    [Fact]
    public void APhilosophySwitchIsDrawnWhereItHappenedAndScrolls()
    {
        var clock = new Clock();
        var trace = new AlivenessTrace(clock);
        trace.SetLevel(0.75);
        trace.Switched("ProAV");
        clock.Now += TimeSpan.FromSeconds(15); // half the window ago

        var switches = new List<(double X, string Name)>();
        AlivenessStrip.Draw(trace, clock.Now, 600, 48, (_, _, _) => { }, (x, name, _) => switches.Add((x, name)));

        Assert.Equal((300.0, "ProAV"), Assert.Single(switches));
    }

    [Fact]
    public void PickingAPhilosophyMarksTheStrip()
    {
        var strip = new AlivenessViewModel(new Clock());
        strip.Switched("ProAV");
        Assert.Equal("ProAV", Assert.Single(strip.Trace.Switches).Name);
    }

    [Fact]
    public void ALabelKeepsItsHeightWhenAnOlderOneScrollsOut()
    {
        // #638 review: high or low is fixed when recorded, not by the label's place among those still shown.
        var clock = new Clock();
        var trace = new AlivenessTrace(clock);
        trace.SetLevel(0.75);
        trace.Switched("ProAV");
        clock.Now += TimeSpan.FromSeconds(20);
        trace.Switched("Searching for updates");
        clock.Now += TimeSpan.FromSeconds(1);
        trace.Switched("Update found");

        Dictionary<string, bool> Heights()
        {
            var drawn = new Dictionary<string, bool>();
            AlivenessStrip.Draw(trace, clock.Now, 600, 48, (_, _, _) => { }, (_, name, low) => drawn[name] = low);
            return drawn;
        }

        var before = Heights();
        clock.Now += TimeSpan.FromSeconds(15); // the first one is past the window and its reach
        var after = Heights();

        Assert.Equal([false, true, false], [before["ProAV"], before["Searching for updates"], before["Update found"]]);
        Assert.False(after.ContainsKey("ProAV"));
        Assert.Equal([true, false], [after["Searching for updates"], after["Update found"]]);
    }
}
