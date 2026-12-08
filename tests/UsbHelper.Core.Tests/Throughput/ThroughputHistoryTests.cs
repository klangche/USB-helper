using UsbHelper.Core.Detection;
using UsbHelper.Core.Throughput;

namespace UsbHelper.Core.Tests.Throughput;

/// <summary>Throughput rates from cumulative counters (#584).</summary>
public class ThroughputHistoryTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;

        public void Advance(double seconds) => Now = Now.AddSeconds(seconds);
    }

    private static ThroughputCounters Counters(long read, long written = 0, long operations = 0) => new(read, written, operations);

    [Fact]
    public void RatesComeFromTheCounterSeries()
    {
        var clock = new Clock();
        var history = new ThroughputHistory(clock);

        history.Record("disk", Counters(1_000, 500, 10));
        clock.Advance(1);
        history.Record("disk", Counters(3_000, 1_500, 30));
        clock.Advance(2);
        history.Record("disk", Counters(7_000, 1_500, 34));

        var rates = history.Rates("disk");
        Assert.Equal(3, rates.Count);
        Assert.Equal((2_000, 1_000, 20), (rates[0].ReadPerSecond, rates[0].WrittenPerSecond, rates[0].OperationsPerSecond));
        Assert.All(rates.Skip(1), rate => Assert.Equal((2_000, 0, 2), (rate.ReadPerSecond, rate.WrittenPerSecond, rate.OperationsPerSecond))); // 2 s, one rate each.
        Assert.Equal(rates[0].Second + 2, rates[2].Second);
    }

    [Fact]
    public void TheFirstReadingIsOnlyTheBaseline()
    {
        var history = new ThroughputHistory(new Clock());

        history.Record("disk", Counters(1_000_000));

        Assert.Empty(history.Rates("disk"));
        Assert.Empty(history.Rates("unknown"));
    }

    [Fact]
    public void AResetOrWrappedCounterGivesNoRateAndANewBaseline()
    {
        var clock = new Clock();
        var history = new ThroughputHistory(clock);

        history.Record("disk", Counters(5_000));
        clock.Advance(1);
        history.Record("disk", Counters(100)); // Went down: the device was reset.
        clock.Advance(1);
        history.Record("disk", Counters(1_100));

        Assert.Equal([1_000.0], history.Rates("disk").Select(rate => rate.ReadPerSecond));
    }

    [Fact]
    public void ASecondReadingInTheSameSecondIsIgnored()
    {
        var clock = new Clock();
        var history = new ThroughputHistory(clock);

        history.Record("disk", Counters(0));
        clock.Advance(0.4);
        history.Record("disk", Counters(400));
        clock.Advance(0.6);
        history.Record("disk", Counters(1_000));

        Assert.Equal([1_000.0], history.Rates("disk").Select(rate => rate.ReadPerSecond));
    }

    // A 1 Hz timer jitters: every second still gets a rate, from the exact time between readings.
    [Fact]
    public void AJitteringTimerGivesSteadyRates()
    {
        var clock = new Clock();
        var history = new ThroughputHistory(clock);
        var start = clock.Now;
        foreach (var at in new[] { 0.95, 2.02, 2.98, 4.03, 4.99, 6.01 })
        {
            clock.Now = start.AddSeconds(at);
            history.Record("disk", Counters((long)(at * 100_000_000)));
        }

        var rates = history.Rates("disk");
        Assert.Equal(6, rates.Count); // Seconds 1 to 6, none missing.
        Assert.Equal(Enumerable.Range(0, 6).Select(index => rates[0].Second + index), rates.Select(rate => rate.Second));
        Assert.All(rates, rate => Assert.Equal(100_000_000, rate.ReadPerSecond, tolerance: 1_000));
    }

    // The view was closed for ten minutes: the next reading is a new baseline, not a ten-minute average.
    [Fact]
    public void AReadingAfterALongGapIsANewBaseline()
    {
        var clock = new Clock();
        var history = new ThroughputHistory(clock);
        history.Record("disk", Counters(0));
        clock.Advance(1);
        history.Record("disk", Counters(1_000));

        clock.Advance(600);
        history.Record("disk", Counters(1_100_000));
        clock.Advance(1);
        history.Record("disk", Counters(1_105_000));

        Assert.Equal([5_000.0], history.Rates("disk").Select(rate => rate.ReadPerSecond)); // The first rate is older than the window.
    }

    [Fact]
    public void ADeviceThatLeavesIsForgotten()
    {
        var clock = new Clock();
        var history = new ThroughputHistory(clock);
        history.Record("disk", Counters(0));
        clock.Advance(1);
        history.Record("disk", Counters(1_000));

        history.Remove("disk");
        clock.Advance(1);
        history.Record("disk", Counters(50_000)); // Back again: a new baseline, not 49 000 per second.

        Assert.Empty(history.Rates("disk"));
    }

    [Fact]
    public void RatesOlderThanTheWindowAreDropped()
    {
        var clock = new Clock();
        var history = new ThroughputHistory(clock);
        history.Record("disk", Counters(0));
        for (var second = 1; second <= 90; second++)
        {
            clock.Advance(1);
            history.Record("disk", Counters(second * 100L));
        }

        Assert.Equal(60, history.Rates("disk").Count);
        clock.Advance(30);
        Assert.Equal(30, history.Rates("disk").Count);
    }

    [Fact]
    public void AHubSumsTheNodesBelowItPerSecond()
    {
        var clock = new Clock();
        var history = new ThroughputHistory(clock);
        var disk = new UsbNode("disk", UsbNodeKind.Device, "Disk", []);
        var adapter = new UsbNode("lan", UsbNodeKind.Device, "Adapter", []);
        var inner = new UsbNode("inner", UsbNodeKind.Hub, "Hub", [new UsbNode("p1", UsbNodeKind.Port, "Port 1", [adapter])]);
        var dock = new UsbNode("dock", UsbNodeKind.Hub, "Dock", [new UsbNode("p1", UsbNodeKind.Port, "Port 1", [disk]), new UsbNode("p2", UsbNodeKind.Port, "Port 2", [inner])]);
        var elsewhere = "other";

        foreach (var id in new[] { "disk", "lan", elsewhere })
        {
            history.Record(id, Counters(0, 0));
        }
        clock.Advance(1);
        history.Record("disk", Counters(1_000, 200));
        history.Record("lan", Counters(300, 50));
        history.Record(elsewhere, Counters(99_999));

        var sum = Assert.Single(history.HubSum(dock));
        Assert.Equal((1_300, 250), (sum.ReadPerSecond, sum.WrittenPerSecond));
        Assert.Equal(300, Assert.Single(history.HubSum(inner)).ReadPerSecond);
        Assert.Empty(history.HubSum(disk));
    }

    // Two devices read a moment apart across a second boundary, one with a skipped reading: the hub still sums both in
    // every second.
    [Fact]
    public void AHubSumLinesUpReadingsAtDifferentTimes()
    {
        var clock = new Clock();
        var history = new ThroughputHistory(clock);
        var hub = new UsbNode("hub", UsbNodeKind.Hub, "Hub",
            [new UsbNode("p1", UsbNodeKind.Port, "Port 1", [new UsbNode("a", UsbNodeKind.Device, "A", [])]),
             new UsbNode("p2", UsbNodeKind.Port, "Port 2", [new UsbNode("b", UsbNodeKind.Device, "B", [])])]);
        var start = clock.Now;
        for (var tick = 0; tick <= 5; tick++)
        {
            clock.Now = start.AddSeconds(tick + 0.999);
            history.Record("a", Counters(tick * 100L));
            clock.Now = start.AddSeconds(tick + 1.001);
            if (tick != 3)
            {
                history.Record("b", Counters(tick * 100L));
            }
        }

        var sums = history.HubSum(hub);
        Assert.Equal(200, sums[^1].ReadPerSecond, tolerance: 1);
        Assert.All(sums.Skip(1), sum => Assert.Equal(200, sum.ReadPerSecond, tolerance: 1));
    }

    [Theory]
    [InlineData(UsbLinkSpeed.High, 60e6, false)]
    [InlineData(UsbLinkSpeed.Super, 625e6, false)]
    [InlineData(UsbLinkSpeed.SuperPlus, 1250e6, true)]
    public void TheSignallingRateFollowsTheLinkSpeed(UsbLinkSpeed speed, double bytesPerSecond, bool atLeast) =>
        Assert.Equal((bytesPerSecond, atLeast), ThroughputHistory.SignallingRate(speed));

    [Fact]
    public void AnUnknownLinkHasNoSignallingRate() => Assert.Null(ThroughputHistory.SignallingRate(null));

    // #585: a node with two sources; one is missed for a moment and comes back without a spike.
    [Fact]
    public void ANodesSourcesAreSummedAndAMissedOneMakesNoSpike()
    {
        var clock = new Clock();
        var history = new ThroughputHistory(clock);
        for (var tick = 0; tick <= 4; tick++)
        {
            history.Record("slot1", "reader", Counters(1_000_000_000 + tick * 100L));
            if (tick != 2)
            {
                history.Record("slot2", "reader", Counters(5_000_000_000 + tick * 50L));
            }
            clock.Advance(1);
        }

        var rates = history.Rates("reader");
        Assert.Equal(4, rates.Count);
        Assert.All(rates, rate => Assert.Equal(150, rate.ReadPerSecond, tolerance: 0.001));
        history.Remove("reader");
        Assert.Empty(history.Rates("reader"));
    }

    // A source that stops reporting (a card taken out, a disk that fails to read) does not freeze its node's rates.
    [Fact]
    public void ASourceThatStopsDoesNotHoldTheNodeBack()
    {
        var clock = new Clock();
        var history = new ThroughputHistory(clock);
        for (var tick = 0; tick <= 20; tick++)
        {
            history.Record("slot1", "reader", Counters(tick * 100L));
            if (tick <= 3)
            {
                history.Record("slot2", "reader", Counters(tick * 50L));
            }
            clock.Advance(1);
        }

        var rates = history.Rates("reader");
        Assert.Equal(clock.Now.ToUnixTimeSeconds() - 1, rates[^1].Second); // Up to the last reading, not stuck at slot2's.
        Assert.Equal(100, rates[^1].ReadPerSecond, tolerance: 0.001);
    }
}
