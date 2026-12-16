using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace UsbHelper.Core.Throughput;

/// <summary>A drive the Speed test can use: its name, where it is mounted and its size.</summary>
public sealed record TestDrive(string Name, string Path, long FreeBytes, long TotalBytes);

/// <summary>What the Speed test measured, in bytes per second; <see cref="BigBytes"/> is the size of the big file (#848).</summary>
public sealed record SpeedTestResult(double WriteBytesPerSecond, double ReadBytesPerSecond, double SmallBytesPerSecond, long BigBytes);

/// <summary>The plain verdict on a result.</summary>
public enum SpeedVerdict
{
    Slow,
    Moderate,
    Fast,
}

/// <summary>
/// The Speed test (#848): one big file written and read back, then a few small ones, on the chosen drive. It stops each
/// part after a few seconds, so it takes about 20 seconds on any drive. It works in a folder of its own and removes it.
/// The system's file cache is bypassed (Windows no-buffering, macOS F_NOCACHE) so the numbers are the drive's, not memory's.
/// </summary>
public static class DiskSpeedTest
{
    /// <summary>The big file is a tenth of the free space, from 64 MiB to 1 GiB.</summary>
    public const long MinBigBytes = 64L << 20;

    public const long MaxBigBytes = 1L << 30;

    public const int SmallFiles = 100;

    public const int SmallFileBytes = 64 << 10;

    private const int Chunk = 1 << 20;
    private const int Alignment = 4096;
    private const int FNoCache = 48; // macOS fcntl F_NOCACHE
    private static readonly TimeSpan BigLimit = TimeSpan.FromSeconds(7);
    private static readonly TimeSpan SmallLimit = TimeSpan.FromSeconds(4);

    /// <summary>The size of the big file for a drive with this much free space; null when there is too little room.</summary>
    public static long? BigSize(long freeBytes)
    {
        var size = Math.Min(MaxBigBytes, freeBytes / 10 / Chunk * Chunk);
        return size >= MinBigBytes ? size : null;
    }

    /// <summary>The verdict by the slower of the big write and the big read (decimal MB/s, as drives are sold).</summary>
    public static SpeedVerdict Verdict(SpeedTestResult result)
    {
        var slowest = Math.Min(result.WriteBytesPerSecond, result.ReadBytesPerSecond);
        return slowest < 40e6 ? SpeedVerdict.Slow : slowest < 200e6 ? SpeedVerdict.Moderate : SpeedVerdict.Fast;
    }

    /// <summary>
    /// The drives to offer: ready, not a network drive, and not the system drive. Windows also lists an external drive as
    /// fixed, so this cannot tell USB from internal; the name and size let the person choose.
    /// </summary>
    public static IReadOnlyList<TestDrive> Drives()
    {
        var found = new List<TestDrive>();
        string? system = OperatingSystem.IsWindows() ? Path.GetPathRoot(Environment.SystemDirectory) : null;
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                var root = drive.RootDirectory.FullName;
                var offered = drive.IsReady && drive.TotalSize > 0 && drive.DriveType is DriveType.Removable or DriveType.Fixed
                    && (OperatingSystem.IsWindows()
                        ? !string.Equals(root, system, StringComparison.OrdinalIgnoreCase)
                        : root.StartsWith("/Volumes/", StringComparison.Ordinal) || root.StartsWith("/media/", StringComparison.Ordinal)
                            || root.StartsWith("/run/media/", StringComparison.Ordinal));
                if (offered)
                {
                    var label = string.IsNullOrWhiteSpace(drive.VolumeLabel) ? Path.GetFileName(root.TrimEnd('/', '\\')) : drive.VolumeLabel;
                    found.Add(new TestDrive(string.IsNullOrWhiteSpace(label) ? root : label, root, drive.AvailableFreeSpace, drive.TotalSize));
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // A drive that went away while listing: left out.
            }
        }
        return found;
    }

    /// <summary>
    /// Runs the test on the drive mounted at <paramref name="drivePath"/>. <paramref name="step"/> is told which part is
    /// running (0 big write, 1 big read, 2 small files). Throws <see cref="IOException"/> when the drive has too little
    /// room or cannot be written, and <see cref="OperationCanceledException"/> when cancelled.
    /// </summary>
    public static SpeedTestResult Run(string drivePath, long freeBytes, Action<int>? step, CancellationToken cancel)
    {
        var big = BigSize(freeBytes) ?? throw new IOException("Not enough free space.");
        var folder = Path.Combine(drivePath, ".usbhelper-speedtest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var buffer = Aligned(Chunk);
            RandomNumberGenerator.Fill(buffer); // not compressible, so no drive shortcut

            step?.Invoke(0);
            var file = Path.Combine(folder, "big");
            var write = Transfer(file, write: true, big, buffer, BigLimit, cancel, out var written);

            step?.Invoke(1);
            var read = Transfer(file, write: false, written, buffer, BigLimit, cancel, out _);

            step?.Invoke(2);
            var small = Small(folder, buffer, cancel);
            return new SpeedTestResult(write, read, small, written);
        }
        finally
        {
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Left behind only if the drive went away.
            }
        }
    }

    // Bytes per second for one file, whole chunks only (no-buffering needs whole sectors); stops at the limit.
    private static double Transfer(string path, bool write, long size, Span<byte> buffer, TimeSpan limit, CancellationToken cancel, out long done)
    {
        using var handle = Open(path, write);
        var clock = Stopwatch.StartNew();
        long offset = 0;
        while (offset < size && clock.Elapsed < limit)
        {
            cancel.ThrowIfCancellationRequested();
            if (write)
            {
                RandomAccess.Write(handle, buffer, offset);
            }
            else
            {
                var got = RandomAccess.Read(handle, buffer, offset);
                if (got == 0)
                {
                    break;
                }
                offset += got;
                continue;
            }
            offset += Chunk;
        }
        if (write)
        {
            RandomAccess.FlushToDisk(handle);
        }
        clock.Stop();
        done = Math.Min(offset, size);
        return done / Math.Max(clock.Elapsed.TotalSeconds, 0.001);
    }

    // Many small files written then read back: total bytes moved per second, file creation included.
    private static double Small(string folder, Span<byte> buffer, CancellationToken cancel)
    {
        var chunk = buffer[..SmallFileBytes];
        var clock = Stopwatch.StartNew();
        long moved = 0;
        var made = 0;
        for (; made < SmallFiles && clock.Elapsed < SmallLimit; made++)
        {
            cancel.ThrowIfCancellationRequested();
            using var handle = Open(Path.Combine(folder, $"s{made}"), write: true);
            RandomAccess.Write(handle, chunk, 0);
            moved += SmallFileBytes;
        }
        for (var i = 0; i < made; i++)
        {
            cancel.ThrowIfCancellationRequested();
            using var handle = Open(Path.Combine(folder, $"s{i}"), write: false);
            moved += RandomAccess.Read(handle, chunk, 0);
        }
        clock.Stop();
        return moved / Math.Max(clock.Elapsed.TotalSeconds, 0.001);
    }

    private static Microsoft.Win32.SafeHandles.SafeFileHandle Open(string path, bool write)
    {
        var options = write ? FileOptions.WriteThrough : FileOptions.None;
        if (OperatingSystem.IsWindows())
        {
            options |= (FileOptions)0x20000000; // FILE_FLAG_NO_BUFFERING
        }
        var handle = write
            ? File.OpenHandle(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, options)
            : File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read, options);
        if (OperatingSystem.IsMacOS())
        {
            _ = Fcntl((int)handle.DangerousGetHandle(), FNoCache, 1);
        }
        return handle;
    }

    // A pinned buffer, cut to start on a 4 KiB boundary as no-buffering needs.
    private static Span<byte> Aligned(int length)
    {
        var array = GC.AllocateUninitializedArray<byte>(length + Alignment, pinned: true);
        var address = Marshal.UnsafeAddrOfPinnedArrayElement(array, 0).ToInt64();
        return array.AsSpan((int)((Alignment - (address % Alignment)) % Alignment), length);
    }

    [DllImport("libc", EntryPoint = "fcntl")]
    private static extern int Fcntl(int fd, int command, int argument);
}
