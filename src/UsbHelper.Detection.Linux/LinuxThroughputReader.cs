using UsbHelper.Core.Throughput;

namespace UsbHelper.Detection.Linux;

/// <summary>
/// Reads the counters of disks and network adapters on USB devices from sysfs, read-only and without root:
/// <list type="bullet">
/// <item>A disk: <c>/sys/block/sdX/stat</c>, whose sectors are 512 bytes whatever the drive's are
/// (https://www.kernel.org/doc/Documentation/block/stat.rst).</item>
/// <item>A network adapter: <c>/sys/class/net/NAME/statistics</c>. .NET's interface statistics lack some on Linux.</item>
/// </list>
/// Each is matched to its USB node by the device folder it lies under.
/// </summary>
public sealed class LinuxThroughputReader : IThroughputReader
{
    private const int SectorBytes = 512;

    private readonly string _sys;

    public LinuxThroughputReader() : this("/sys")
    {
    }

    internal LinuxThroughputReader(string sys) => _sys = sys;

    /// <inheritdoc/>
    public IReadOnlyList<ThroughputSource> Read(IReadOnlySet<string> nodeIds)
    {
        var folders = new Dictionary<string, string>(StringComparer.Ordinal);
        var sources = new List<ThroughputSource>();
        try
        {
            UsbTreeBuilder.Build(_sys, folders);
            Add(Path.Combine(_sys, "block"), "disk-", Disk, folders, nodeIds, sources);
            Add(Path.Combine(_sys, "class", "net"), "", Adapter, folders, nodeIds, sources);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Something was unplugged during the read: what was read so far.
        }
        return sources;
    }

    private static void Add(string list, string prefix, Func<string, ThroughputCounters?> read,
        Dictionary<string, string> folders, IReadOnlySet<string> nodeIds, List<ThroughputSource> sources)
    {
        if (!Directory.Exists(list))
        {
            return;
        }
        foreach (var link in new DirectoryInfo(list).EnumerateFileSystemInfos())
        {
            var folder = link.ResolveLinkTarget(returnFinalTarget: true)?.FullName;
            for (var current = folder; current != null; current = Path.GetDirectoryName(current))
            {
                if (folders.TryGetValue(current, out var node) && nodeIds.Contains(node))
                {
                    if (read(folder!) is { } counters)
                    {
                        // The kernel gives a name such as sda to the next drive once it is free, so the node is part of the id.
                        sources.Add(new ThroughputSource($"{prefix}{link.Name}@{node}", node, counters));
                    }
                    break;
                }
            }
        }
    }

    // reads, reads merged, sectors read, ms reading, writes, writes merged, sectors written, ...
    private static ThroughputCounters? Disk(string folder)
    {
        var fields = Text(Path.Combine(folder, "stat"))?.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return fields is { Length: > 6 }
            && long.TryParse(fields[0], out var reads) && long.TryParse(fields[2], out var sectorsRead)
            && long.TryParse(fields[4], out var writes) && long.TryParse(fields[6], out var sectorsWritten)
                ? new ThroughputCounters(sectorsRead * SectorBytes, sectorsWritten * SectorBytes, reads + writes)
                : null;
    }

    private static ThroughputCounters? Adapter(string folder)
    {
        long? Number(string name) => long.TryParse(Text(Path.Combine(folder, "statistics", name)), out var value) ? value : null;
        return (Number("rx_bytes"), Number("tx_bytes"), Number("rx_packets"), Number("tx_packets")) is
            ({ } received, { } sent, { } packetsReceived, { } packetsSent)
                ? new ThroughputCounters(received, sent, packetsReceived + packetsSent)
                : null;
    }

    private static string? Text(string file)
    {
        try
        {
            return File.ReadAllText(file).Trim();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
