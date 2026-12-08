using UsbHelper.Core.Throughput;
using UsbHelper.Detection.Windows;

namespace UsbHelper.Detection.Windows.Tests;

/// <summary>DISK_PERFORMANCE counters (#585).</summary>
public class DiskPerformanceTests
{
    [Fact]
    public void TheCountersAreReadFromTheirOffsets()
    {
        var buffer = new byte[DiskPerformance.Size];
        BitConverter.GetBytes(5_000_000_000L).CopyTo(buffer, 0);
        BitConverter.GetBytes(7_000L).CopyTo(buffer, 8);
        BitConverter.GetBytes(123L).CopyTo(buffer, 16); // ReadTime: not a counter we use.
        BitConverter.GetBytes(10u).CopyTo(buffer, 40);
        BitConverter.GetBytes(uint.MaxValue).CopyTo(buffer, 44);

        Assert.Equal(new ThroughputCounters(5_000_000_000, 7_000, 10L + uint.MaxValue), DiskPerformance.Parse(buffer, DiskPerformance.Size));
    }

    [Fact]
    public void AShortAnswerGivesNoCounters() => Assert.Null(DiskPerformance.Parse(new byte[DiskPerformance.Size], 40));
}
