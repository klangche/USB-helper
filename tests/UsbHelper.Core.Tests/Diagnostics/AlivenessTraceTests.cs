using UsbHelper.Core.Diagnostics;
using static UsbHelper.Core.Tests.Detection.TestTree;

namespace UsbHelper.Core.Tests.Diagnostics;

/// <summary>The aliveness strip's levels and marks (#470, #471), with a clock the test moves.</summary>
public class AlivenessTraceTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 6, 9, 30, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Theory]
    [InlineData(OutcomeKind.Good, false, 3, 0.75)]
    [InlineData(OutcomeKind.Unknown, false, 3, 0.75)]
    [InlineData(OutcomeKind.PotentiallyUnstable, false, 3, 0.25)]
    [InlineData(OutcomeKind.Unstable, false, 3, -0.5)]
    [InlineData(OutcomeKind.Good, true, 3, -0.5)]
    [InlineData(OutcomeKind.Good, false, 0, 0.0)]
    [InlineData(OutcomeKind.Unknown, false, 0, 0.0)]
    public void TheLevelFollowsTheRatingMeasuredProblemsAndConnectedDevices(
        OutcomeKind rating, bool measured, int connected, double expected) =>
        Assert.Equal(expected, AlivenessTrace.Level(rating, measured, connected, answering: true));

    [Fact]
    public void AnUnstableRatingStaysBelowTheLineWithNothingConnected() =>
        Assert.Equal(-0.5, AlivenessTrace.Level(OutcomeKind.Unstable, false, 0, answering: true));

    [Fact]
    public void APotentiallyUnstableRatingStaysAboveTheLineWithNothingConnected() =>
        Assert.Equal(0.25, AlivenessTrace.Level(OutcomeKind.PotentiallyUnstable, false, 0, answering: true));

    [Fact]
    public void AWatcherThatDoesNotAnswerHasNoLevel() =>
        Assert.Null(AlivenessTrace.Level(OutcomeKind.Unstable, true, 3, answering: false));

    [Fact]
    public void LevelsAndMarksAreKeptWithTheirTimeForThirtySeconds()
    {
        var clock = new Clock();
        var trace = new AlivenessTrace(clock);
        var start = clock.Now;

        trace.SetLevel(0.75);
        trace.Mark(TraceMark.Connect);
        clock.Now += TimeSpan.FromSeconds(10);
        trace.SetLevel(-0.5);
        trace.Mark(TraceMark.Ripple);

        Assert.Equal([new(start, 0.75), new(start.AddSeconds(10), -0.5)], trace.Levels);
        Assert.Equal([new(start, TraceMark.Connect), new(start.AddSeconds(10), TraceMark.Ripple)], trace.Marks);

        clock.Now += TimeSpan.FromSeconds(26); // the first mark is 36 s old: past the window and its reach
        trace.Mark(TraceMark.Tick);

        Assert.Equal([TraceMark.Ripple, TraceMark.Tick], trace.Marks.Select(mark => mark.Mark));
        // The level in force at the left edge stays, so the line starts there and is not empty.
        Assert.Equal([0.75, -0.5], trace.Levels.Select(level => level.Level));

        clock.Now += TimeSpan.FromSeconds(31);
        trace.SetLevel(null);

        Assert.Equal([-0.5, null], trace.Levels.Select(level => level.Level));
    }

    [Fact]
    public void WhatScrolledOutIsGoneWithoutANewEvent()
    {
        var clock = new Clock();
        var trace = new AlivenessTrace(clock);

        trace.SetLevel(0.75);
        trace.Mark(TraceMark.Connect);
        clock.Now += TimeSpan.FromSeconds(36);

        Assert.Empty(trace.Marks);
        Assert.Equal([0.75], trace.Levels.Select(level => level.Level));
    }

    [Fact]
    public void AnUnstableRatingIsUnstableAgainWhenTheWatcherRecovers()
    {
        var clock = new Clock();
        var trace = new AlivenessTrace(clock);

        foreach (var answering in new[] { true, false, true })
        {
            trace.SetLevel(AlivenessTrace.Level(OutcomeKind.Unstable, false, 0, answering));
            clock.Now += TimeSpan.FromSeconds(1);
        }

        Assert.Equal([-0.5, null, -0.5], trace.Levels.Select(level => level.Level));
    }

    [Fact]
    public void TheSameLevelTwiceIsKeptOnce()
    {
        var trace = new AlivenessTrace(new Clock());

        trace.SetLevel(0.75);
        trace.SetLevel(0.75);

        Assert.Single(trace.Levels);
    }

    [Fact]
    public void OnlyWhatIsOnTheComputersOwnUserPortsCountsAsConnected()
    {
        // Port 1 is built in (a webcam), port 2 holds a hub with a device, port 3 is empty, port 4 is not known.
        var root = Hub("root", Device("cam"), Hub("dock", Device("kbd")), null, Device("stick")).Connectable(false, true, true, null);

        Assert.Equal(2, AlivenessTrace.ExternalCount([Controller("c", root)]));
        Assert.Equal(0, AlivenessTrace.ExternalCount([Controller("c", Hub("root", Device("cam"), null).Connectable(false, true))]));
    }

    [Fact]
    public void ATickNextToAConnectOrDisconnectIsDropped()
    {
        var clock = new Clock();
        var trace = new AlivenessTrace(clock);

        trace.Mark(TraceMark.Tick);
        trace.Mark(TraceMark.Connect); // the log line written for the same plug
        clock.Now += TimeSpan.FromMilliseconds(100);
        trace.Mark(TraceMark.Tick);
        clock.Now += TimeSpan.FromSeconds(1);
        trace.Mark(TraceMark.Tick);

        Assert.Equal([TraceMark.Connect, TraceMark.Tick], trace.Marks.Select(mark => mark.Mark));
    }

    [Fact]
    public void TheValueIsTheLevelWithTheMarksOnIt()
    {
        var clock = new Clock();
        var trace = new AlivenessTrace(clock);
        Assert.Null(trace.ValueAt(clock.Now));

        trace.SetLevel(0.75);
        clock.Now += TimeSpan.FromSeconds(2);
        Assert.Equal(0.75, trace.ValueAt(clock.Now));
        Assert.Equal(0.75, trace.TargetAt(clock.Now));

        trace.Mark(TraceMark.Connect);
        Assert.True(trace.ValueAt(clock.Now) > 1.2);
        clock.Now += TimeSpan.FromSeconds(3);
        trace.Mark(TraceMark.Disconnect);
        Assert.True(trace.ValueAt(clock.Now) < 0.3);
    }

    [Fact]
    public void ALevelChangeGlidesAndTheDeadWatcherDrawsNothing()
    {
        var clock = new Clock();
        var trace = new AlivenessTrace(clock);
        trace.SetLevel(0.75);
        clock.Now += TimeSpan.FromSeconds(2);
        var change = clock.Now;
        trace.SetLevel(-0.5);
        clock.Now += TimeSpan.FromSeconds(2);

        Assert.InRange(trace.ValueAt(change.AddMilliseconds(300))!.Value, -0.49, 0.74);
        Assert.Equal(-0.5, trace.ValueAt(change.AddSeconds(1)));
        Assert.Equal(-0.5, trace.TargetAt(change.AddMilliseconds(1)));

        trace.SetLevel(null);
        clock.Now += TimeSpan.FromSeconds(1);
        Assert.Null(trace.ValueAt(clock.Now));
        Assert.Null(trace.TargetAt(clock.Now));

        // Back again: the line starts at its level, not gliding up from the bottom.
        trace.SetLevel(0.75);
        Assert.Equal(0.75, trace.ValueAt(clock.Now));
    }

    [Fact]
    public void AMarkAndAGlideAtTheLeftEdgeDoNotSnapAway()
    {
        var clock = new Clock();
        var trace = new AlivenessTrace(clock);
        trace.SetLevel(0.75);
        clock.Now += TimeSpan.FromSeconds(2);
        var at = clock.Now;
        trace.Mark(TraceMark.Connect);
        trace.SetLevel(-0.5);

        // Just past the window: the mark's tail and the glide are still at the strip's left edge.
        clock.Now = at + AlivenessTrace.Window + TimeSpan.FromMilliseconds(100);
        _ = trace.Marks;

        Assert.True(trace.ValueAt(at.AddMilliseconds(200)) > -0.5 + 0.3);
        Assert.InRange(trace.ValueAt(at.AddMilliseconds(300))!.Value, -0.49, 1.5);
    }

    [Fact]
    public void AfterTheGlideTheValueIsTheLevelExactly()
    {
        var clock = new Clock();
        var trace = new AlivenessTrace(clock);
        trace.SetLevel(0.25);
        clock.Now += AlivenessTrace.Glide;

        Assert.Equal(0.25, trace.ValueAt(clock.Now));
    }

    [Fact]
    public void ACopyHasTheSameLineAndDoesNotChangeWithTheTrace()
    {
        var clock = new Clock();
        var trace = new AlivenessTrace(clock);
        var changes = 0;
        trace.Changed += () => changes++;
        trace.SetLevel(0.75);
        trace.Mark(TraceMark.Connect);
        Assert.Equal(2, changes);

        var copy = trace.Copy();
        trace.SetLevel(-0.5);
        trace.Mark(TraceMark.Ripple);

        Assert.Equal([0.75], copy.Levels.Select(level => level.Level));
        Assert.Equal([TraceMark.Connect], copy.Marks.Select(mark => mark.Mark));
        Assert.Equal(4, changes);
    }

    [Fact]
    public void TheSameLevelAgainOrADroppedTickIsNoChange()
    {
        var trace = new AlivenessTrace(new Clock());
        trace.SetLevel(0.75);
        trace.Mark(TraceMark.Connect);
        var changes = 0;
        trace.Changed += () => changes++;

        trace.SetLevel(0.75);
        trace.Mark(TraceMark.Tick);

        Assert.Equal(0, changes);
    }

    // #714: a user action is a label only; the line keeps its level.
    [Fact]
    public void AUserActionLabelDoesNotRestartTheLine()
    {
        var clock = new Clock();
        var trace = new AlivenessTrace(clock);
        trace.SetLevel(0.75);
        clock.Now += TimeSpan.FromSeconds(5);

        trace.Switched("Opened Settings", restarts: false);

        Assert.Equal("Opened Settings", Assert.Single(trace.Copy().Switches).Name);
        Assert.Equal(0.75, trace.ValueAt(clock.Now));
        Assert.Equal(0.75, trace.ValueAt(clock.Now.AddMilliseconds(300)));
    }

    [Fact]
    public void APhilosophySwitchRestartsTheLineFromTheCentre()
    {
        var clock = new Clock();
        var trace = new AlivenessTrace(clock);
        trace.SetLevel(0.75);
        clock.Now += TimeSpan.FromSeconds(5);
        var switched = clock.Now;

        trace.Switched("ProAV");
        trace.SetLevel(0.75); // the same rating after the switch

        Assert.Equal(("ProAV", switched), (trace.Switches[^1].Name, trace.Switches[^1].At));
        Assert.Equal(0.75, trace.ValueAt(switched.AddMilliseconds(-1)));
        Assert.InRange(trace.ValueAt(switched)!.Value, 0, 0.1);
        Assert.InRange(trace.ValueAt(switched.AddMilliseconds(300))!.Value, 0.2, 0.55);
        Assert.Equal(0.75, trace.ValueAt(switched.AddSeconds(1)));
        Assert.Single(trace.Copy().Switches);

        clock.Now += AlivenessTrace.Window + AlivenessTrace.Reach + TimeSpan.FromSeconds(1);
        Assert.Empty(trace.Switches);
    }
}
