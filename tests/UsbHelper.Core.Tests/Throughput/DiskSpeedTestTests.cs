using System.Diagnostics;
using UsbHelper.Core.Throughput;

namespace UsbHelper.Core.Tests.Throughput;

public class DiskSpeedTestTests
{
    [Fact]
    public void NoRoomMeansNoTest()
    {
        Assert.Null(DiskSpeedTest.BigSize(0, 100e6));
        Assert.Null(DiskSpeedTest.BigSize(100L << 20, 100e6)); // a tenth is under 16 MiB
    }

    [Fact]
    public void ASlowDriveGetsTheSmallestBigFile() =>
        Assert.Equal(DiskSpeedTest.MinBigBytes, DiskSpeedTest.BigSize(100L << 30, 1e6));

    [Fact]
    public void AFastDriveNeverGetsMoreThanOneGiB() =>
        Assert.Equal(DiskSpeedTest.MaxBigBytes, DiskSpeedTest.BigSize(100L << 30, 3e9));

    [Fact]
    public void TheBigFileIsAboutSevenSecondsOfTheProbeSpeedAndATenthOfFreeSpaceAtMost()
    {
        var size = DiskSpeedTest.BigSize(100L << 30, 50e6)!.Value;
        Assert.InRange(size, 330e6, 350e6); // 50 MB/s for 7 s, in whole MiB
        Assert.Equal(200L << 20, DiskSpeedTest.BigSize(2000L << 20, 1e9)); // a tenth of 2000 MiB
    }

    [Theory]
    [InlineData(20e6, 1 << 20)]
    [InlineData(500e6, 4 << 20)]
    public void SlowDrivesGetSmallerMediumFiles(double rate, int expected) =>
        Assert.Equal(expected, DiskSpeedTest.MediumFileBytes(rate));

    [Theory]
    [InlineData(30e6, 500e6, SpeedVerdict.Slow)]
    [InlineData(500e6, 30e6, SpeedVerdict.Slow)] // the slower of the two counts
    [InlineData(100e6, 150e6, SpeedVerdict.Moderate)]
    [InlineData(400e6, 450e6, SpeedVerdict.Fast)]
    public void VerdictFollowsTheSlowerBigRate(double write, double read, SpeedVerdict expected) =>
        Assert.Equal(expected, DiskSpeedTest.Verdict(new SpeedTestResult(write, read, 1e6, 1e5, 1L << 30)));

    [Fact]
    public void RunMeasuresAllThreePassesWithinTheLimitAndCleansUp()
    {
        var root = Directory.CreateTempSubdirectory("speedtest").FullName;
        try
        {
            var parts = new List<int>();
            var clock = Stopwatch.StartNew();
            var result = DiskSpeedTest.Run(root, 1L << 40, parts.Add, CancellationToken.None);
            Assert.True(clock.Elapsed < DiskSpeedTest.TotalLimit + TimeSpan.FromSeconds(5));
            Assert.Equal([0, 1, 2, 3], parts);
            Assert.True(result.WriteBytesPerSecond > 0 && result.ReadBytesPerSecond > 0
                && result.MediumBytesPerSecond > 0 && result.TinyBytesPerSecond > 0);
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

    [Fact]
    public void CancellingStopsTheTestAndCleansUp()
    {
        var root = Directory.CreateTempSubdirectory("speedtest").FullName;
        try
        {
            using var cancel = new CancellationTokenSource();
            Assert.Throws<OperationCanceledException>(() =>
                DiskSpeedTest.Run(root, 1L << 40, part => cancel.Cancel(), cancel.Token));
            Assert.Empty(Directory.GetFileSystemEntries(root));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
