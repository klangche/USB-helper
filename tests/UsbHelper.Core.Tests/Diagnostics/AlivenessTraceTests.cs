using UsbHelper.Core.Diagnostics;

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

        clock.Now += TimeSpan.FromSeconds(25); // the first mark is 35 s old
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
        clock.Now += TimeSpan.FromSeconds(31);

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
}
