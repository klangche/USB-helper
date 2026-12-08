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

    // The node id must be the one the tree builder gives the same device.
    [Fact]
    public void TheNodeIdIsTheTreesDeviceId()
    {
        var tree = UsbTreeBuilder.Build([new RegistryEntry("AppleT6000USBXHCI", "c", false, new Dictionary<string, object> { ["locationID"] = 0x01000000L },
            [new RegistryEntry("IOUSBHostDevice", "drive", true,
                new Dictionary<string, object> { ["locationID"] = 0x01100000L, ["idVendor"] = 0x0781L, ["idProduct"] = 0x5581L }, [])])]);
        var device = tree[0].Children[0].Children[0].Children[0];

        Assert.Equal(device.Id, BlockStorageStatistics.NodeId(0x01100000));
    }
}
