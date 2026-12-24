using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace UsbHelper.Core.Throughput;

/// <summary>A drive the Speed test can use: its name, where it is mounted and its size.</summary>
public sealed record TestDrive(string Name, string Path, long FreeBytes, long TotalBytes);

/// <summary>
/// What the Speed test measured, in bytes per second: the big file written and read back, then the smaller files and the
/// tiny files (each written and read back as one rate). <see cref="BigBytes"/> is the size of the big file (#848).
/// </summary>
public sealed record SpeedTestResult(double WriteBytesPerSecond, double ReadBytesPerSecond, double MediumBytesPerSecond, double TinyBytesPerSecond, long BigBytes);

/// <summary>The plain verdict on a result.</summary>
public enum SpeedVerdict
{
    Slow,
    Moderate,
    Fast,
}

/// <summary>
/// The Speed test (#848), in three passes on the chosen drive: one big file, a few smaller files, many tiny files. The
/// whole test never runs longer than <see cref="TotalLimit"/> and never writes more than a fixed amount, so it cannot wear
/// a drive whatever its speed: a quick first write finds the speed, the files are sized from it, and every pass stops at
/// its own time limit. It works in a folder of its own and removes it. The system's file cache is bypassed (Windows
/// no-buffering, macOS F_NOCACHE, Linux posix_fadvise) so the numbers are the drive's, not memory's.
/// </summary>
public static class DiskSpeedTest
{
    /// <summary>The whole test stops by here, whatever the drive's speed.</summary>
    public static readonly TimeSpan TotalLimit = TimeSpan.FromSeconds(30);

    /// <summary>The big file is at most 1 GiB and a tenth of the free space; at least 16 MiB.</summary>
    public const long MinBigBytes = 16L << 20;

    public const long MaxBigBytes = 1L << 30;

    /// <summary>The smaller files: this many, of <see cref="MediumFileBytes"/> (1 MiB on a slow drive, else 4 MiB).</summary>
    public const int MediumFiles = 32;

    /// <summary>The tiny files: this many, of 4 KiB.</summary>
    public const int TinyFiles = 400;

    public const int TinyFileBytes = 4 << 10;

    /// <summary>Drives slower than this get the smaller of the two medium sizes (decimal bytes per second).</summary>
    public const double SlowDrive = 50e6;

    private const int Chunk = 1 << 20;
    private const int Alignment = 4096;
    private const int FNoCache = 48; // macOS fcntl F_NOCACHE
    private const int ProbeChunks = 8;
    private const int FAdvDontNeed = 4; // Linux POSIX_FADV_DONTNEED

    // How long each part may run; the total is also held to TotalLimit.
    private static readonly TimeSpan ProbeLimit = TimeSpan.FromSeconds(1.5);
    private static readonly TimeSpan BigLimit = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan MediumLimit = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan TinyLimit = TimeSpan.FromSeconds(4);

    /// <summary>
    /// The size of the big file for a drive with this much free space and this write speed (bytes per second, from the
    /// probe): what the drive moves in about 7 seconds, within 16 MiB to 1 GiB and a tenth of the free space; null when
    /// there is too little room.
    /// </summary>
    public static long? BigSize(long freeBytes, double probeBytesPerSecond)
    {
        var room = Math.Min(MaxBigBytes, freeBytes / 10 / Chunk * Chunk);
        if (room < MinBigBytes)
        {
            return null;
        }
        var wanted = (long)(probeBytesPerSecond * 7) / Chunk * Chunk;
        return Math.Clamp(wanted, MinBigBytes, room);
    }

    /// <summary>The size of each smaller file for a drive with this write speed.</summary>
    public static int MediumFileBytes(double probeBytesPerSecond) => probeBytesPerSecond < SlowDrive ? 1 << 20 : 4 << 20;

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
    /// running (0 big write, 1 big read, 2 smaller files, 3 tiny files). Throws <see cref="IOException"/> when the drive has
    /// too little room or cannot be written, and <see cref="OperationCanceledException"/> when cancelled.
    /// </summary>
    public static SpeedTestResult Run(string drivePath, long freeBytes, Action<int>? step, CancellationToken cancel)
    {
        var total = Stopwatch.StartNew();
        if (BigSize(freeBytes, MaxBigBytes) is null)
        {
            throw new IOException("Not enough free space.");
        }
        var folder = Path.Combine(drivePath, ".usbhelper-speedtest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var buffer = Aligned(Chunk);
            RandomNumberGenerator.Fill(buffer); // not compressible, so no drive shortcut

            // A few MiB written first: the speed the rest is sized from.
            var probe = Transfer(Path.Combine(folder, "probe"), write: true, ProbeChunks * (long)Chunk, buffer, Within(total, ProbeLimit), cancel, out _);
            var big = BigSize(freeBytes, probe) ?? throw new IOException("Not enough free space.");

            step?.Invoke(0);
            var file = Path.Combine(folder, "big");
            var write = Transfer(file, write: true, big, buffer, Within(total, BigLimit), cancel, out var written);

            step?.Invoke(1);
            var read = Transfer(file, write: false, written, buffer, Within(total, BigLimit), cancel, out _);
            File.Delete(file); // frees the room before the rest

            step?.Invoke(2);
            var medium = Many(folder, "m", MediumFiles, MediumFileBytes(probe), buffer, Within(total, MediumLimit), cancel);

            step?.Invoke(3);
            var tiny = Many(folder, "t", TinyFiles, TinyFileBytes, buffer, Within(total, TinyLimit), cancel);
            return new SpeedTestResult(write, read, medium, tiny, written);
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

    // The part's own limit, or what is left of the whole test's if that is less (never negative).
    private static TimeSpan Within(Stopwatch total, TimeSpan own) =>
        TimeSpan.FromTicks(Math.Clamp((TotalLimit - total.Elapsed).Ticks, 0, own.Ticks));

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

    // Many files of one size, written then read back: total bytes moved per second, file creation included. Stops at the limit.
    private static double Many(string folder, string prefix, int count, int fileBytes, Span<byte> buffer, TimeSpan limit, CancellationToken cancel)
    {
        var chunk = buffer[..(fileBytes > Chunk ? Chunk : fileBytes)];
        var clock = Stopwatch.StartNew();
        long moved = 0;
        var made = 0;
        for (; made < count && clock.Elapsed < limit * 0.6; made++)
        {
            cancel.ThrowIfCancellationRequested();
            using var handle = Open(Path.Combine(folder, $"{prefix}{made}"), write: true);
            for (long offset = 0; offset < fileBytes; offset += chunk.Length)
            {
                RandomAccess.Write(handle, chunk, offset);
                moved += chunk.Length;
            }
        }
        for (var i = 0; i < made && clock.Elapsed < limit; i++)
        {
            cancel.ThrowIfCancellationRequested();
            using var handle = Open(Path.Combine(folder, $"{prefix}{i}"), write: false);
            for (long offset = 0; offset < fileBytes; offset += chunk.Length)
            {
                moved += RandomAccess.Read(handle, chunk, offset);
            }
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
        else if (OperatingSystem.IsLinux() && !write)
        {
            // Drops the file from the page cache, so the read comes from the drive. It is all on the drive already: every
            // write went through (O_SYNC) and was flushed.
            _ = PosixFadvise((int)handle.DangerousGetHandle(), 0, 0, FAdvDontNeed);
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

    [DllImport("libc", EntryPoint = "posix_fadvise")]
    private static extern int PosixFadvise(int fd, long offset, long length, int advice);
}
