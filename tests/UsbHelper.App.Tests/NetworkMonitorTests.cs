using UsbHelper.App.ViewModels;
using UsbHelper.Core.Throughput;
using Xunit;

namespace UsbHelper.App.Tests;

public sealed class NetworkMonitorTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 20, 9, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static readonly NetworkAdapterInfo Wired = new("a", "Ethernet 5", 1_000_000_000);
    private static readonly NetworkAdapterInfo Wifi = new("b", "Wi-Fi", 0);

    [Fact]
    public async Task The_chosen_adapter_shows_in_out_ping_and_link()
    {
        var clock = new Clock();
        long received = 0;
        var monitor = new NetworkMonitor(() => [Wired, Wifi], _ => (received, received / 2), _ => Task.FromResult<double?>(3), clock);
        monitor.Refresh();
        Assert.True(monitor.HasChoice);
        Assert.Equal(Wired, monitor.Chosen);

        await monitor.SampleAsync();
        clock.Now = clock.Now.AddSeconds(1);
        received = 2_000_000;
        await monitor.SampleAsync();

        Assert.Contains("In 2 MB/s", monitor.Text);
        Assert.Contains("Out 1 MB/s", monitor.Text);
        Assert.Contains("3 ms", monitor.Text);
        Assert.Contains("1 Gbps", monitor.Text);
    }

    [Fact]
    public async Task No_gateway_answer_is_said_and_one_adapter_has_no_choice()
    {
        var clock = new Clock();
        var monitor = new NetworkMonitor(() => [Wifi], _ => (0, 0), _ => Task.FromResult<double?>(null), clock);
        monitor.Refresh();
        Assert.False(monitor.HasChoice);
        await monitor.SampleAsync();
        clock.Now = clock.Now.AddSeconds(1);
        await monitor.SampleAsync();
        Assert.Contains("no answer", monitor.Text);
    }
}
