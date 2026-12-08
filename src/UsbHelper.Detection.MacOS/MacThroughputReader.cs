using System.Runtime.Versioning;
using UsbHelper.Core.Throughput;

namespace UsbHelper.Detection.MacOS;

/// <summary>
/// Reads the counters of disks and network adapters on USB devices (#586), read-only and with no administrator rights:
/// <list type="bullet">
/// <item>A disk: its IOBlockStorageDriver's "Statistics" (<see cref="BlockStorageStatistics"/>).</item>
/// <item>A network adapter: its interface statistics (<see cref="ThroughputMatching.Adapters"/>), found by the
/// IOEthernetInterface's "BSD Name".</item>
/// </list>
/// Each is matched to its USB node by walking up the IOService plane to the IOUSBHostDevice above it, whose locationID
/// names the node as the tree does.
/// </summary>
[SupportedOSPlatform("macos")]
public sealed class MacThroughputReader : IThroughputReader
{
    private const string ServicePlane = "IOService";

    // Deeper than any real chain from a disk or adapter to its USB device.
    private const int MaxSteps = 32;

    /// <inheritdoc/>
    public IReadOnlyList<ThroughputSource> Read(IReadOnlySet<string> nodeIds)
    {
        var sources = new List<ThroughputSource>();
        foreach (var driver in Services("IOBlockStorageDriver"))
        {
            try
            {
                if (Owner(driver, nodeIds) is { } node
                    && BlockStorageStatistics.Parse(IoKit.NumberDictionary(driver, "Statistics")) is { } counters
                    && IoKit.IORegistryEntryGetRegistryEntryID(driver, out var id) == 0)
                {
                    sources.Add(new ThroughputSource($"disk-{id:x}", node, counters));
                }
            }
            finally
            {
                IoKit.IOObjectRelease(driver);
            }
        }

        var owners = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var adapter in Services("IOEthernetInterface"))
        {
            try
            {
                if (Owner(adapter, nodeIds) is { } node && IoKit.Property(adapter, "BSD Name") is string { Length: > 0 } name)
                {
                    owners[name] = node;
                }
            }
            finally
            {
                IoKit.IOObjectRelease(adapter);
            }
        }

        sources.AddRange(ThroughputMatching.Adapters(owners));
        return sources;
    }

    // Every registered service of a class; the caller releases each.
    private static List<uint> Services(string className)
    {
        var found = new List<uint>();
        var matching = IoKit.IOServiceMatching(className);
        if (matching == IntPtr.Zero || IoKit.IOServiceGetMatchingServices(0, matching, out var iterator) != 0)
        {
            return found;
        }

        try
        {
            for (var service = IoKit.IOIteratorNext(iterator); service != 0; service = IoKit.IOIteratorNext(iterator))
            {
                found.Add(service);
            }
        }
        finally
        {
            IoKit.IOObjectRelease(iterator);
        }

        return found;
    }

    // The USB node above an entry: the first IOUSBHostDevice up the IOService plane, if its node is one of nodeIds.
    private static string? Owner(uint entry, IReadOnlySet<string> nodeIds)
    {
        var current = entry;
        var owned = false; // The caller releases the entry itself; this releases the parents it takes.
        try
        {
            for (var step = 0; step < MaxSteps; step++)
            {
                if (IoKit.IOObjectConformsTo(current, "IOUSBHostDevice"))
                {
                    return IoKit.Property(current, "locationID") is long location
                        && BlockStorageStatistics.NodeId(location) is var node && nodeIds.Contains(node)
                            ? node
                            : null;
                }

                if (IoKit.IORegistryEntryGetParentEntry(current, ServicePlane, out var parent) != 0)
                {
                    return null;
                }

                if (owned)
                {
                    IoKit.IOObjectRelease(current);
                }

                current = parent;
                owned = true;
            }

            return null;
        }
        finally
        {
            if (owned)
            {
                IoKit.IOObjectRelease(current);
            }
        }
    }
}
