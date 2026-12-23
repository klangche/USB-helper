using System.Collections.ObjectModel;
using System.Globalization;
using UsbHelper.App.Resources;
using UsbHelper.Core.Throughput;

namespace UsbHelper.App.ViewModels;

/// <summary>
/// The live network line of the speed test: the adapter the user picked, what it receives and sends each second, its link
/// speed and the ping to its gateway, all from the system's own numbers.
/// </summary>
public sealed class NetworkMonitor : ObservableObject
{
    private readonly Func<IReadOnlyList<NetworkAdapterInfo>> list;
    private readonly Func<string, (long Received, long Sent)?> counters;
    private readonly Func<string, Task<double?>> ping;
    private readonly TimeProvider clock;
    private NetworkAdapterInfo? chosen;
    private (long Received, long Sent, DateTimeOffset At)? last;
    private string text = "";

    public NetworkMonitor(Func<IReadOnlyList<NetworkAdapterInfo>>? list = null, Func<string, (long, long)?>? counters = null,
        Func<string, Task<double?>>? ping = null, TimeProvider? clock = null)
    {
        this.list = list ?? NetworkAdapters.List;
        this.counters = counters ?? (id => NetworkAdapters.Counters(id));
        this.ping = ping ?? NetworkAdapters.PingAsync;
        this.clock = clock ?? TimeProvider.System;
    }

    public ObservableCollection<NetworkAdapterInfo> Adapters { get; } = [];

    /// <summary>The adapter that is watched.</summary>
    public NetworkAdapterInfo? Chosen
    {
        get => chosen;
        set
        {
            if (SetField(ref chosen, value))
            {
                last = null;
                Text = "";
            }
        }
    }

    /// <summary>True when the computer has more than one adapter to choose from.</summary>
    public bool HasChoice => Adapters.Count > 1;

    public bool HasAdapters => Adapters.Count > 0;

    /// <summary>"In 2 MB/s · Out 0 kB/s · Ping 3 ms · Link 1 Gbps"; empty before the first second.</summary>
    public string Text
    {
        get => text;
        private set => SetField(ref text, value);
    }

    /// <summary>Lists the adapters again, keeping the choice while it is still there.</summary>
    public void Refresh()
    {
        var found = list();
        Adapters.Clear();
        foreach (var adapter in found)
        {
            Adapters.Add(adapter);
        }
        Chosen = found.FirstOrDefault(adapter => adapter.Id == chosen?.Id) ?? found.FirstOrDefault();
        OnPropertyChanged(nameof(HasChoice));
        OnPropertyChanged(nameof(HasAdapters));
    }

    /// <summary>One step: the rates since the last one and the ping.</summary>
    public async Task SampleAsync()
    {
        if (Chosen is not { } adapter)
        {
            return;
        }
        var now = clock.GetUtcNow();
        if (counters(adapter.Id) is not { } read)
        {
            Text = "";
            return;
        }
        var previous = last;
        last = (read.Received, read.Sent, now);
        if (previous is not { } before || (now - before.At).TotalSeconds <= 0)
        {
            return;
        }
        var seconds = (now - before.At).TotalSeconds;
        var answer = await ping(adapter.Id).ConfigureAwait(true);
        var link = adapter.LinkBitsPerSecond > 0
            ? " · " + string.Format(CultureInfo.CurrentCulture, Strings.TestsNetworkLink, Bits(adapter.LinkBitsPerSecond))
            : "";
        Text = string.Format(CultureInfo.CurrentCulture, Strings.TestsNetworkNow,
            TestsViewModel.Rate((read.Received - before.Received) / seconds),
            TestsViewModel.Rate((read.Sent - before.Sent) / seconds),
            answer is { } ms ? string.Format(CultureInfo.CurrentCulture, "{0:0} ms", ms) : Strings.TestsNetworkNoPing) + link;
    }

    private static string Bits(long bitsPerSecond) => bitsPerSecond >= 1_000_000_000
        ? string.Format(CultureInfo.CurrentCulture, "{0:0.#} Gbps", bitsPerSecond / 1e9)
        : string.Format(CultureInfo.CurrentCulture, "{0:0} Mbps", bitsPerSecond / 1e6);
}
