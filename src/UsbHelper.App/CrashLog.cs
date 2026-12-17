using System.Diagnostics;
using UsbHelper.Core.Diagnostics;

namespace UsbHelper.App;

/// <summary>
/// The log on disk, and the record of a run that ended abnormally. Every log line of a run is appended to <c>{pid}.log</c>
/// (about 256 KB at most; the oldest half is dropped when it grows past that), and <c>{pid}.running</c> exists while the
/// app runs. A clean exit deletes both. At the next start a marker whose process is gone means that run crashed, was killed
/// or lost power: its log is kept as <c>crash-*.log</c> until the user answers the offer to report it. The same code runs
/// on Windows and macOS. Nothing here sends anything, and a failing disk never stops the app.
/// </summary>
public sealed class CrashLog
{
    /// <summary>The size at which the log drops its oldest half.</summary>
    public const long MaxBytes = 256 * 1024;

    private const int KeptCrashes = 3;
    private readonly string folder;
    private readonly int pid;
    private readonly object gate = new();

    /// <summary>The log of this run; set by <see cref="Program"/> before anything else starts.</summary>
    public static CrashLog? Current { get; set; }

    /// <summary>The folder next to settings.json, for the running app.</summary>
    public static CrashLog Open() =>
        new(Path.Combine(Path.GetDirectoryName(Settings.SettingsFile.Default.Path)!, "log"), Environment.ProcessId, IsRunning);

    /// <param name="isRunning">Whether a process id belongs to a running process; the test replaces it.</param>
    public CrashLog(string folder, int pid, Func<int, bool> isRunning)
    {
        this.folder = folder;
        this.pid = pid;
        try
        {
            Directory.CreateDirectory(folder);
            Collect(isRunning);
            File.WriteAllText(MarkerPath, "");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // No log on disk this run; the app is not affected.
        }
    }

    private string LogPath => Path.Combine(folder, $"{pid}.log");

    private string MarkerPath => Path.Combine(folder, $"{pid}.running");

    /// <summary>Appends one entry of the in-memory log.</summary>
    public void Append(LogEntry entry) => Write(entry.ToString());

    /// <summary>An exception nothing caught: its type, message and stack, without the user's name or home folder.</summary>
    public void Unhandled(object? exception) => Write($"Unhandled exception: {Scrub(exception?.ToString() ?? "unknown")}");

    /// <summary>A task exception nobody observed: logged, but the run goes on.</summary>
    public void Unobserved(Exception exception) => Write($"Unobserved task exception: {Scrub(exception.ToString())}");

    /// <summary>The run ended normally: its log and marker are deleted.</summary>
    public void Clean()
    {
        lock (gate)
        {
            TryDelete(LogPath);
            TryDelete(MarkerPath);
        }
    }

    /// <summary>The log of the newest run that ended abnormally; null when none, or when it cannot be read.</summary>
    public string? PendingText()
    {
        try
        {
            var newest = Crashes().OrderByDescending(file => file, StringComparer.Ordinal).FirstOrDefault();
            return newest == null ? null : File.ReadAllText(newest);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Forgets every crash log: the user answered, or never wants to be asked.</summary>
    public void Dismiss()
    {
        foreach (var file in Crashes())
        {
            TryDelete(file);
        }
    }

    /// <summary>The home folder and the user's name become "~" and "user", so a report holds no personal data.</summary>
    public static string Scrub(string text)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (home.Length > 1)
        {
            text = text.Replace(home, "~", StringComparison.OrdinalIgnoreCase);
        }
        return Environment.UserName.Length > 1 ? text.Replace(Environment.UserName, "user", StringComparison.OrdinalIgnoreCase) : text;
    }

    private IEnumerable<string> Crashes() =>
        Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "crash-*.log") : [];

    // Every marker whose process is gone belongs to a run that did not end normally; its log becomes a crash log.
    private void Collect(Func<int, bool> isRunning)
    {
        foreach (var marker in Directory.EnumerateFiles(folder, "*.running"))
        {
            if (!int.TryParse(Path.GetFileNameWithoutExtension(marker), out var other) || (other != pid && isRunning(other)))
            {
                continue;
            }
            var log = Path.Combine(folder, $"{other}.log");
            if (File.Exists(log))
            {
                File.Move(log, Path.Combine(folder, $"crash-{DateTime.Now:yyyyMMdd-HHmmss}-{other}.log"), overwrite: true);
            }
            TryDelete(marker);
        }
        foreach (var old in Crashes().OrderByDescending(file => file, StringComparer.Ordinal).Skip(KeptCrashes))
        {
            TryDelete(old);
        }
    }

    private void Write(string line)
    {
        lock (gate)
        {
            try
            {
                File.AppendAllText(LogPath, line + "\n");
                if (new FileInfo(LogPath).Length > MaxBytes)
                {
                    var lines = File.ReadAllLines(LogPath);
                    File.WriteAllLines(LogPath, lines.Skip(lines.Length / 2));
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // A full or locked disk: the line is lost, the app goes on.
            }
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static bool IsRunning(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return !process.HasExited;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }
}
