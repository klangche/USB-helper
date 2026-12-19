using UsbHelper.App.ViewModels;
using UsbHelper.Core.Throughput;

namespace UsbHelper.App.Tests;

/// <summary>The one-button Speed test of the Tests window (#848).</summary>
public class SpeedTestPanelTests
{
    private static readonly TestDrive Stick = new("SanDisk", "/Volumes/SanDisk", 100L << 30, 128L << 30);

    private static readonly TestDrive Small = new("Old stick", "/Volumes/Old", 4L << 30, 8L << 30);

    private static TestsViewModel Model(Func<string, long, Action<int>, CancellationToken, SpeedTestResult> run, params TestDrive[] drives)
    {
        var model = new TestsViewModel(() => new TestsSnapshot([], new Dictionary<string, UsbHelper.Core.Topology.HubHalf>()))
        {
            DriveLister = () => drives.Length == 0 ? [Stick] : drives,
            SpeedTestRunner = run,
        };
        model.RefreshDrives();
        Assert.All(model.TestDrives, choice => Assert.False(choice.IsChecked)); // a test writes to a drive: never pre-ticked
        foreach (var choice in model.TestDrives)
        {
            choice.IsChecked = true;
        }
        return model;
    }

    [Fact]
    public async Task EveryTickedDriveGetsItsOwnLineWithThreeNumbersAndAVerdict()
    {
        var model = Model((_, _, step, _) =>
        {
            step(0);
            return new SpeedTestResult(412e6, 438e6, 96e6, 1e5, 1L << 30);
        });
        await model.RunSpeedTest();
        var row = Assert.Single(model.SpeedTestRows);
        Assert.True(row.HasNumbers);
        Assert.Equal("412 MB/s", row.Write);
        Assert.Equal("438 MB/s", row.Read);
        Assert.Equal("96 MB/s", row.Medium);
        Assert.Equal("100 kB/s", row.Tiny);
        Assert.StartsWith("Fast", row.Status);
        Assert.False(model.IsTestRunning);
    }

    [Fact]
    public async Task UntickedDrivesAreSkippedAndEachRunsWithItsOwnFreeSpace()
    {
        var asked = new List<(string Path, long Free)>();
        var model = Model((path, free, _, _) =>
        {
            asked.Add((path, free));
            return new SpeedTestResult(1e8, 1e8, 1e6, 1e5, 1L << 30);
        }, Stick, Small);
        model.TestDrives[0].IsChecked = false;
        await model.RunSpeedTest();
        Assert.Equal([(Small.Path, Small.FreeBytes)], asked);
        model.TestDrives[1].IsChecked = false;
        Assert.False(model.RunSpeedTestCommand.CanExecute(null));
    }

    [Fact]
    public async Task ADriveThatCannotBeWrittenSaysSoAndShowsNoNumbers()
    {
        var model = Model((_, _, _, _) => throw new IOException("Read-only file system"));
        await model.RunSpeedTest();
        var row = Assert.Single(model.SpeedTestRows);
        Assert.False(row.HasNumbers);
        Assert.Contains("Read-only file system", row.Status);
    }

    [Fact]
    public async Task ClearEmptiesTheResultsAndTheLogButNotWhileATestRuns()
    {
        var model = Model((_, _, _, _) => new SpeedTestResult(1e8, 1e8, 1e6, 1e5, 1L << 30));
        await model.RunSpeedTest();
        Assert.NotEmpty(model.LiveLog);
        model.ClearCommand.Execute(null);
        Assert.Empty(model.SpeedTestRows);
        Assert.Empty(model.LiveLog);
    }

    [Fact]
    public async Task TheAppIsKeptAwakeWhileATestRunsAndReleasedAfter()
    {
        var awake = new Awake();
        var model = Model((_, _, _, _) => new SpeedTestResult(1e8, 1e8, 1e6, 1e5, 1L << 30));
        model.KeepAwake = () => awake;
        await model.RunSpeedTest();
        Assert.True(awake.Disposed);
    }

    private sealed class Awake : IDisposable
    {
        public bool Disposed { get; private set; }

        public void Dispose() => Disposed = true;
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
