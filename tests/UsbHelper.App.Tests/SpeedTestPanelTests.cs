using UsbHelper.App.ViewModels;
using UsbHelper.Core.Throughput;

namespace UsbHelper.App.Tests;

/// <summary>The one-button Speed test of the Tests window (#848).</summary>
public class SpeedTestPanelTests
{
    private static readonly TestDrive Stick = new("SanDisk", "/Volumes/SanDisk", 100L << 30, 128L << 30);

    private static TestsViewModel Model(Func<string, long, Action<int>, CancellationToken, SpeedTestResult> run)
    {
        var model = new TestsViewModel(() => new TestsSnapshot([], new Dictionary<string, UsbHelper.Core.Topology.HubHalf>()))
        {
            DriveLister = () => [Stick],
            SpeedTestRunner = run,
        };
        model.RefreshDrives();
        return model;
    }

    [Fact]
    public async Task FirstDriveIsChosenAndTestShowsThreeNumbersAndAVerdict()
    {
        var model = Model((_, _, step, _) =>
        {
            step(0);
            return new SpeedTestResult(412e6, 438e6, 96e6, 1L << 30);
        });
        Assert.Equal(Stick, model.SelectedDrive);
        await model.RunSpeedTest();
        Assert.True(model.HasTestResult);
        Assert.Equal("412 MB/s", model.TestWriteText);
        Assert.Equal("438 MB/s", model.TestReadText);
        Assert.Equal("96 MB/s", model.TestSmallText);
        Assert.StartsWith("Fast", model.TestStatus);
        Assert.False(model.IsTestRunning);
    }

    [Fact]
    public async Task ADriveThatCannotBeWrittenSaysSoAndShowsNoNumbers()
    {
        var model = Model((_, _, _, _) => throw new IOException("Read-only file system"));
        await model.RunSpeedTest();
        Assert.False(model.HasTestResult);
        Assert.Contains("Read-only file system", model.TestStatus);
    }

    [Fact]
    public void NoDrivesMeansNothingToRun()
    {
        var model = new TestsViewModel(() => new TestsSnapshot([], new Dictionary<string, UsbHelper.Core.Topology.HubHalf>())) { DriveLister = () => [] };
        model.RefreshDrives();
        Assert.True(model.HasNoTestDrives);
        Assert.False(model.RunSpeedTestCommand.CanExecute(null));
    }
}
