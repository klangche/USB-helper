using UsbHelper.Core.Throughput;

namespace UsbHelper.Detection.MacOS;

/// <summary>One entry on the way up the IOService plane: whether it is a USB device, and its locationID if so.</summary>
internal sealed record ChainLink(string ClassName, bool IsUsbDevice, long? LocationId);

/// <summary>
/// The USB node a disk or adapter belongs to (#586), from its IOService chain (the entry first, then its providers): the
/// nearest USB device in the chain whose node is one of the tree's, by the same rule as Windows
/// (<see cref="ThroughputMatching.OwnerOf"/>): a USB device not in the tree is passed for the hub or dock above it.
/// </summary>
internal static class ServiceChain
{
    public static string? Owner(IReadOnlyList<ChainLink> chain, IReadOnlySet<string> nodeIds)
    {
        var ids = chain.Select((link, index) => link is { IsUsbDevice: true, LocationId: { } location }
            ? UsbTreeBuilder.DeviceId(location)
            : $"entry-{index}").ToList();
        var parent = ids.Zip(ids.Skip(1)).ToDictionary(pair => pair.First, pair => pair.Second);
        return ids.Count == 0 ? null : ThroughputMatching.OwnerOf(ids[0], id => parent.GetValueOrDefault(id), nodeIds);
    }
}
