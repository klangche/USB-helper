using UsbHelper.Core.Throughput;
using UsbHelper.Detection.MacOS;

namespace UsbHelper.Detection.MacOS.Tests;

/// <summary>An IOBlockStorageDriver's "Statistics" as counters (#586), as ioreg shows them for a USB drive.</summary>
public class BlockStorageStatisticsTests
{
    [Fact]
    public void TheStatisticsAreTheSameCountersAsOnWindows()
    {
        var statistics = new Dictionary<string, long>
        {
            ["Bytes (Read)"] = 5_000_000_000,
            ["Bytes (Write)"] = 7_000,
            ["Operations (Read)"] = 10,
            ["Operations (Write)"] = 4,
            ["Total Time (Read)"] = 123_456, // Not a counter we use.
        };

        Assert.Equal(new ThroughputCounters(5_000_000_000, 7_000, 14), BlockStorageStatistics.Parse(statistics));
    }

    [Fact]
    public void MissingByteCountsGiveNoCounters()
    {
        Assert.Null(BlockStorageStatistics.Parse(null));
        Assert.Null(BlockStorageStatistics.Parse(new Dictionary<string, long> { ["Bytes (Read)"] = 1 }));
    }
}
