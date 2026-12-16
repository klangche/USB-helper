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

    /// <summary>
    /// Keeps macOS from napping the app while a test runs (#848): a covered or background window is otherwise paused, and
    /// the counters and the clock stop until it is brought back. Dispose ends it; null where the system has no such call.
    /// </summary>
    public static IDisposable? KeepAwake() => MacAppActivity.Begin("Testing drive speed");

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

    // The USB node above an entry: its IOService chain, matched by the shared rule (ServiceChain).
    private static string? Owner(uint entry, IReadOnlySet<string> nodeIds) => ServiceChain.Owner(Chain(entry), nodeIds);

    // The entry and its providers up the IOService plane, as far as MaxSteps.
    private static List<ChainLink> Chain(uint entry)
    {
        var chain = new List<ChainLink>();
        var current = entry;
        var owned = false; // The caller releases the entry itself; this releases the parents it takes.
        try
        {
            for (var step = 0; step < MaxSteps; step++)
            {
                var isUsbDevice = IoKit.IOObjectConformsTo(current, "IOUSBHostDevice");
                chain.Add(new ChainLink(IoKit.ClassName(current) ?? "", isUsbDevice,
                    isUsbDevice ? RegistryEntry.Number(IoKit.Property(current, "locationID")) : null));
                if (IoKit.IORegistryEntryGetParentEntry(current, ServicePlane, out var parent) != 0)
                {
                    break;
                }

                if (owned)
                {
                    IoKit.IOObjectRelease(current);
                }

                current = parent;
                owned = true;
            }

            return chain;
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
