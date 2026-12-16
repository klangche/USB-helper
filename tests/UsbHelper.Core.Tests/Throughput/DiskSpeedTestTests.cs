using UsbHelper.Core.Throughput;

namespace UsbHelper.Core.Tests.Throughput;

public class DiskSpeedTestTests
{
    [Theory]
    [InlineData(0L, null)]
    [InlineData(500L << 20, null)] // a tenth is under 64 MiB
    [InlineData(640L << 20, 64L << 20)]
    [InlineData(5L << 30, 536870912L)]
    [InlineData(100L << 30, 1L << 30)] // never more than 1 GiB
    public void BigSizeIsATenthOfFreeSpaceWithinLimits(long free, long? expected) =>
        Assert.Equal(expected, DiskSpeedTest.BigSize(free));

    [Theory]
    [InlineData(30e6, 500e6, SpeedVerdict.Slow)]
    [InlineData(500e6, 30e6, SpeedVerdict.Slow)] // the slower of the two counts
    [InlineData(100e6, 150e6, SpeedVerdict.Moderate)]
    [InlineData(400e6, 450e6, SpeedVerdict.Fast)]
    public void VerdictFollowsTheSlowerBigRate(double write, double read, SpeedVerdict expected) =>
        Assert.Equal(expected, DiskSpeedTest.Verdict(new SpeedTestResult(write, read, 1e6, 1L << 30)));

    [Fact]
    public void RunMeasuresAFolderAndCleansUp()
    {
        var root = Directory.CreateTempSubdirectory("speedtest").FullName;
        try
        {
            var result = DiskSpeedTest.Run(root, 1L << 40, null, CancellationToken.None);
            Assert.True(result.WriteBytesPerSecond > 0 && result.ReadBytesPerSecond > 0 && result.SmallBytesPerSecond > 0);
            Assert.Empty(Directory.GetFileSystemEntries(root));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void RunRefusesADriveWithTooLittleRoom() =>
        Assert.Throws<IOException>(() => DiskSpeedTest.Run(Path.GetTempPath(), 10L << 20, null, CancellationToken.None));
}
