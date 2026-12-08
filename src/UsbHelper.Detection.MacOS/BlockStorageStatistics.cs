using UsbHelper.Core.Throughput;

namespace UsbHelper.Detection.MacOS;

/// <summary>
/// An IOBlockStorageDriver's "Statistics" as counters (#586): "Bytes (Read)", "Bytes (Write)" and "Operations (Read)"
/// plus "Operations (Write)", the same meaning as Windows' DISK_PERFORMANCE (#585).
/// </summary>
internal static class BlockStorageStatistics
{
    /// <summary>The counters; null when a byte count is missing. Missing operation counts are 0.</summary>
    public static ThroughputCounters? Parse(IReadOnlyDictionary<string, long>? statistics) =>
        statistics != null && statistics.TryGetValue("Bytes (Read)", out var read) && statistics.TryGetValue("Bytes (Write)", out var written)
            ? new ThroughputCounters(read, written,
                statistics.GetValueOrDefault("Operations (Read)") + statistics.GetValueOrDefault("Operations (Write)"))
            : null;

    /// <summary>The USB node id of a device with this locationID, as the tree builder names it.</summary>
    public static string NodeId(long locationId) => $"usb-device-{locationId:x8}";
}
