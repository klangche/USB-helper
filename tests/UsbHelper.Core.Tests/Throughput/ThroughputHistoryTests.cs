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
        Assert.Equal(2, rates.Count);
        Assert.Equal((2_000, 1_000, 20), (rates[0].ReadPerSecond, rates[0].WrittenPerSecond, rates[0].OperationsPerSecond));
        Assert.Equal((2_000, 0, 2), (rates[1].ReadPerSecond, rates[1].WrittenPerSecond, rates[1].OperationsPerSecond)); // Over 2 s.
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

    [Theory]
    [InlineData(UsbLinkSpeed.High, 60e6, false)]
    [InlineData(UsbLinkSpeed.Super, 625e6, false)]
    [InlineData(UsbLinkSpeed.SuperPlus, 1250e6, true)]
    public void TheLinkMaximumFollowsTheLinkSpeed(UsbLinkSpeed speed, double bytesPerSecond, bool atLeast) =>
        Assert.Equal((bytesPerSecond, atLeast), ThroughputHistory.LinkMaximum(speed));

    [Fact]
    public void AnUnknownLinkHasNoMaximum() => Assert.Null(ThroughputHistory.LinkMaximum(null));
}
