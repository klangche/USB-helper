using System.Net.NetworkInformation;
using System.Runtime.Versioning;

namespace UsbHelper.Core.Throughput;

/// <summary>One disk or network adapter and its counters, on the USB node it belongs to (#585, #586).</summary>
/// <param name="SourceId">An id that stays the same while the source is present (a disk's interface path, an adapter's id).</param>
public sealed record ThroughputSource(string SourceId, string NodeId, ThroughputCounters Counters);

/// <summary>
/// Reads the counters of the disks and network adapters on USB devices, one backend per system (#585 Windows, #586
/// macOS), each mapping its counters as <see cref="ThroughputCounters"/> says. Read-only, no administrator rights.
/// </summary>
public interface IThroughputReader
{
    /// <summary>The sources on any of these USB nodes now; a source not on one of them is left out.</summary>
    IReadOnlyList<ThroughputSource> Read(IReadOnlySet<string> nodeIds);
}

/// <summary>Finds the USB node a disk or adapter belongs to through its system's device tree (#585, #586).</summary>
public static class ThroughputMatching
{
    // Deeper than any real chain from a disk or adapter to its USB device; a loop in bad data ends here.
    private const int MaxSteps = 32;

    /// <summary>
    /// The nearest of <paramref name="nodeIds"/> on the way up from <paramref name="start"/> (itself included), or null when
    /// none is: a disk inside the computer, or one whose chain cannot be read.
    /// </summary>
    public static string? OwnerOf(string start, Func<string, string?> parentOf, IReadOnlySet<string> nodeIds)
    {
        var current = start;
        for (var step = 0; step < MaxSteps && current != null; step++)
        {
            if (nodeIds.Contains(current))
            {
                return current;
            }
            current = parentOf(current);
        }
        return null;
    }

    /// <summary>
    /// The counters of the network adapters in <paramref name="owners"/> (adapter id → USB node), the same way on every
    /// system (#585, #586): bytes received (read), bytes sent (written), packets both ways (operations). The id is what
    /// <see cref="NetworkInterface.Id"/> gives: "{GUID}" on Windows, the BSD name ("en5") on macOS. An adapter that cannot
    /// be read is left out, never guessed.
    /// </summary>
    [SupportedOSPlatform("windows")]
    [SupportedOSPlatform("macos")]
    public static IReadOnlyList<ThroughputSource> Adapters(IReadOnlyDictionary<string, string> owners)
    {
        if (owners.Count == 0)
        {
            return [];
        }
        NetworkInterface[] adapters;
        try
        {
            adapters = NetworkInterface.GetAllNetworkInterfaces();
        }
        catch (NetworkInformationException)
        {
            return [];
        }
        var sources = new List<ThroughputSource>();
        foreach (var adapter in adapters)
        {
            if (!owners.TryGetValue(adapter.Id, out var node))
            {
                continue;
            }
            try
            {
                var statistics = adapter.GetIPStatistics();
                sources.Add(new ThroughputSource(adapter.Id, node, new ThroughputCounters(
                    statistics.BytesReceived,
                    statistics.BytesSent,
                    statistics.UnicastPacketsReceived + statistics.NonUnicastPacketsReceived
                        + statistics.UnicastPacketsSent + statistics.NonUnicastPacketsSent)));
            }
            catch (Exception exception) when (exception is NetworkInformationException or PlatformNotSupportedException)
            {
                // Gone, or a statistic this system does not give: left out this time.
            }
        }
        return sources;
    }
}
