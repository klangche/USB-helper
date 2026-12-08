using UsbHelper.Core.Throughput;

namespace UsbHelper.Detection.Windows;

/// <summary>
/// The counters in a DISK_PERFORMANCE answer to IOCTL_DISK_PERFORMANCE (#585): BytesRead at 0 and BytesWritten at 8
/// (LARGE_INTEGER), ReadCount at 40 and WriteCount at 44 (DWORD), as ntdddisk.h lays them out on every architecture.
/// </summary>
internal static class DiskPerformance
{
    /// <summary>The answer's size; Windows fills at least up to the counts.</summary>
    public const int Size = 88;

    /// <summary>
    /// Bytes read, bytes written and read plus write operations; null when the answer is too short. The counts are
    /// DWORDs: when one wraps, that one reading only sets a new baseline (<see cref="ThroughputHistory"/>).
    /// </summary>
    public static ThroughputCounters? Parse(byte[] buffer, int returned) => returned >= 48 && buffer.Length >= 48
        ? new ThroughputCounters(
            BitConverter.ToInt64(buffer, 0),
            BitConverter.ToInt64(buffer, 8),
            (long)BitConverter.ToUInt32(buffer, 40) + BitConverter.ToUInt32(buffer, 44))
        : null;
}
