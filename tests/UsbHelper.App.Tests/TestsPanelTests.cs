using Avalonia;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.Detection;
using UsbHelper.Core.Throughput;
using UsbHelper.Core.Topology;

namespace UsbHelper.App.Tests;

/// <summary>The Tests panel (#587): ticks, Start and Stop, Speed and Reconnects. Facts only.</summary>
public class TestsPanelTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;

        public void Advance(double seconds) => Now = Now.AddSeconds(seconds);
    }

    private sealed class Reader : IThroughputReader
    {
        public long Read { get; set; }

        public int Calls { get; private set; }

        public IReadOnlySet<string>? Asked { get; private set; }

        IReadOnlyList<ThroughputSource> IThroughputReader.Read(IReadOnlySet<string> nodeIds)
        {
            Calls++;
            Asked = nodeIds;
            return nodeIds.Contains("DISK") ? [new ThroughputSource(@"\\disk0", "DISK", new ThroughputCounters(Read, Read / 2, 0))] : [];
        }
    }

    private static UsbNode Port(string id, UsbNode? on = null) => new(id, UsbNodeKind.Port, id, on == null ? [] : [on]);

    // A controller, its root hub, a dock (hub) with a drive on it.
    private static readonly UsbNode Disk = new("DISK", UsbNodeKind.Device, "Samsung T7", []) { LinkSpeed = UsbLinkSpeed.Super };
    private static readonly UsbNode Dock = new("DOCK", UsbNodeKind.Hub, "HUB Genesys USB 3.0", [Port("DOCK|1", Disk)]) { LinkSpeed = UsbLinkSpeed.Super };
    private static readonly IReadOnlyList<UsbNode> Tree =
        [new UsbNode("C1", UsbNodeKind.Controller, "Controller", [new UsbNode("ROOT", UsbNodeKind.Hub, "Root", [Port("ROOT|1", Dock)])])];

    private static (TestsViewModel Tests, Clock Clock, Reader Reader) NewPanel()
    {
        var clock = new Clock();
        var reader = new Reader();
        var tests = new TestsViewModel(() => new TestsSnapshot(Tree, new Dictionary<string, HubHalf>()), clock) { Reader = reader };
        return (tests, clock, reader);
    }

    [Fact]
    public void EveryTestStartsTickedAndNothingRunsOrReadsBeforeStart()
    {
        var (tests, _, reader) = NewPanel();

        Assert.True(tests.Speed);
        Assert.True(tests.Reconnects);
        Assert.False(tests.IsRunning);
        Assert.True(tests.StartCommand.CanExecute(null));
        Assert.False(tests.StopCommand.CanExecute(null));
        Assert.Equal(0, reader.Calls);
    }

    [Fact]
    public void StartNeedsATick()
    {
        var (tests, _, _) = NewPanel();

        tests.Speed = false;
        tests.Reconnects = false;

        Assert.False(tests.StartCommand.CanExecute(null));
    }

    [Fact]
    public async Task SpeedShowsTheDriveAndTheSumOnItsDockButNotTheRootHub()
    {
        var (tests, clock, reader) = NewPanel();
        tests.StartCommand.Execute(null);

        await tests.Sample();
        clock.Advance(1);
        reader.Read = 400_000_000;
        await tests.Sample();

        Assert.Equal(["DISK", "DOCK"], tests.SpeedRows.Select(row => row.Id));
        var disk = tests.SpeedRows[0];
        Assert.Equal("Samsung T7", disk.Name);
        Assert.Equal(400e6, disk.Rates[^1].ReadPerSecond);
        Assert.Equal(5e9 / 8, disk.Link);
        Assert.Equal("Read 400 MB/s · Write 200 MB/s · Link 5 Gbps", disk.NowText);
        Assert.Equal("HUB Genesys USB 3.0 (sum)", tests.SpeedRows[1].Name);
        Assert.Contains("DISK", reader.Asked!);
        Assert.True(tests.HasSpeedResults);
    }

    [Fact]
    public async Task StopEndsReadingAndKeepsTheResults()
    {
        var (tests, clock, reader) = NewPanel();
        tests.StartCommand.Execute(null);
        await tests.Sample();
        clock.Advance(1);
        reader.Read = 1_000;
        await tests.Sample();
        clock.Advance(4);

        tests.StopCommand.Execute(null);
        var calls = reader.Calls;
        await tests.Sample();

        Assert.False(tests.IsRunning);
        Assert.Equal(calls, reader.Calls);
        Assert.Single(tests.SpeedRows, row => row.Id == "DISK");
        Assert.Equal("Stopped after 0:05", tests.ElapsedText);
    }

    [Fact]
    public async Task SpeedUntickedReadsNothing()
    {
        var (tests, _, reader) = NewPanel();
        tests.Speed = false;
        tests.StartCommand.Execute(null);

        await tests.Sample();

        Assert.Equal(0, reader.Calls);
        Assert.False(tests.ShowsNoSpeed);
    }

    [Fact]
    public void ReconnectsCountsPerDeviceOnlyWhileRunning()
    {
        var (tests, _, _) = NewPanel();
        var unplug = new UsbChange(UsbChangeKind.Removed, "DOCK", Port("DOCK|1"));
        tests.Changed([unplug], Tree);
        Assert.Empty(tests.ReconnectRows);

        tests.StartCommand.Execute(null);
        Assert.True(tests.ShowsNoReconnects);
        tests.Changed([unplug], Tree);
        tests.Changed([new UsbChange(UsbChangeKind.Added, "DOCK", Port("DOCK|1", Disk))], Tree);
        tests.Changed([new UsbChange(UsbChangeKind.Reconnected, "DOCK", Port("DOCK|1", Disk))], Tree);
        tests.Changed([new UsbChange(UsbChangeKind.Changed, "DOCK", Port("DOCK|1", Disk))], Tree);

        var row = Assert.Single(tests.ReconnectRows);
        Assert.Equal("Samsung T7", row.Name);
        Assert.Equal("1 plugged in, 1 unplugged, 1 reconnected", row.Text);
        Assert.False(tests.ShowsNoReconnects);
    }

    [Fact]
    public void UnpluggingADockCountsEveryDeviceOnIt()
    {
        var (tests, _, _) = NewPanel();
        tests.StartCommand.Execute(null);

        tests.Changed([new UsbChange(UsbChangeKind.Removed, "ROOT", Port("ROOT|1"))], Tree);

        Assert.Equal(["HUB Genesys USB 3.0", "Samsung T7"], tests.ReconnectRows.Select(row => row.Name));
    }

    [Theory]
    [InlineData(0, "0 B/s")]
    [InlineData(38_000, "38 kB/s")]
    [InlineData(412_000_000, "412 MB/s")]
    [InlineData(1_250_000_000, "1.3 GB/s")]
    public void RatesReadInDecimalUnits(double bytes, string expected)
    {
        var culture = Thread.CurrentThread.CurrentCulture;
        Thread.CurrentThread.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
        try
        {
            Assert.Equal(expected, TestsViewModel.Rate(bytes));
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = culture;
        }
    }

    [Fact]
    public void TheChartPutsTheNewestSecondAtTheRightAndTheLinkAtTheTop()
    {
        var lines = new List<(Point From, Point To, ChartLine Kind)>();
        ThroughputRate[] rates = [new(100, 0, 0, 0), new(101, 50, 25, 0)];

        ThroughputChart.Draw(rates, 100, 600, 50, (from, to, kind) => lines.Add((from, to, kind)));

        var link = Assert.Single(lines, line => line.Kind == ChartLine.Link);
        Assert.Equal(1, link.From.Y);
        var read = Assert.Single(lines, line => line.Kind == ChartLine.Read);
        Assert.Equal(600, read.To.X);
        Assert.Equal(590, read.From.X);
        Assert.Equal(25, read.To.Y);
        Assert.Single(lines, line => line.Kind == ChartLine.Written);
    }

    [Fact]
    public void TheChartGrowsAboveALinkThatCarriesMore()
    {
        var lines = new List<(Point From, Point To, ChartLine Kind)>();
        ThroughputRate[] rates = [new(1, 0, 0, 0), new(2, 200, 0, 0)];

        ThroughputChart.Draw(rates, 100, 600, 50, (from, to, kind) => lines.Add((from, to, kind)));

        Assert.Equal(1, lines.Single(line => line.Kind == ChartLine.Read).To.Y);
        Assert.Equal(25, lines.Single(line => line.Kind == ChartLine.Link).From.Y);
    }

    [Fact]
    public void AGapBreaksTheChartLine()
    {
        var lines = new List<(Point From, Point To, ChartLine Kind)>();
        ThroughputRate[] rates = [new(1, 5, 5, 0), new(9, 5, 5, 0)];

        ThroughputChart.Draw(rates, null, 600, 50, (from, to, kind) => lines.Add((from, to, kind)));

        Assert.Empty(lines);
    }
}
