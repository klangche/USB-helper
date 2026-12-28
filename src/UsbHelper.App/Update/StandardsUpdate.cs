using System.Globalization;
using UsbHelper.App.Standards;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.Diagnostics;

namespace UsbHelper.App.Update;

/// <summary>
/// A newer USB standards page without a new app version (owner 2026-12-27), the way <see cref="DatabaseUpdate"/> gets
/// database files: in the background, <c>standards/</c> on the database branch is downloaded when it is newer,
/// read in full, stored and shown. Any failure keeps the page in use and adds one line to the log.
/// </summary>
/// <param name="folder">The cache, <c>standards-cache/</c> next to settings.json: one folder per commit and <c>current</c>.</param>
/// <param name="builtIn">The built-in copy's commit.</param>
public sealed class StandardsUpdate(
    HttpClient http, string appVersion, string folder, EventLog log, TimeSpan timeout, SettingsViewModel settings, DatabaseVersion? builtIn)
{
    public static string NextTo(string settingsPath) => Path.Combine(Path.GetDirectoryName(settingsPath)!, "standards-cache");

    /// <summary>The downloaded page when it is newer than the built-in one and still reads, else the built-in one.</summary>
    public static StandardsContent LoadAtStart(string folder, DatabaseVersion? builtIn)
    {
        try
        {
            if (Cached(folder) is { } version && version.IsNewerThan(builtIn))
            {
                var files = Path.Combine(folder, version.Sha);
                return StandardsContent.Read(Directory.EnumerateFiles(files, "*", SearchOption.AllDirectories)
                    .ToDictionary(path => Path.GetRelativePath(files, path).Replace('\\', '/'), File.ReadAllBytes));
            }
        }
        catch (Exception)
        {
            // Whatever is wrong with the cache, the app starts with the built-in page. Without "current" the next check
            // downloads it again.
            try
            {
                File.Delete(Path.Combine(folder, "current"));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Tried again at the next start.
            }
        }
        return StandardsContent.Embedded();
    }

    private static DatabaseVersion? Cached(string folder)
    {
        var current = Path.Combine(folder, "current");
        return File.Exists(current) ? DatabaseVersion.Parse(File.ReadAllText(current), builtIn: false) : null;
    }

    private Task running = Task.CompletedTask;

    /// <summary>
    /// At start, on Refresh and on "Check for updates". A newer page shows at once. Never throws. Off with "Download
    /// database updates". Call on the UI thread.
    /// </summary>
    public Task CheckAsync() => running.IsCompleted ? running = RunAsync() : running;

    /// <summary>True when the last check could not finish, so it has to be made again.</summary>
    public bool Failed { get; private set; }

    private async Task RunAsync()
    {
        Failed = false;
        if (!settings.DownloadDatabaseUpdates)
        {
            return;
        }
        using var cancel = new CancellationTokenSource(timeout);
        try
        {
            var newest = await DatabaseCheck.NewestInAsync(http, appVersion, StandardsContent.Folder, cancel.Token);
            var cached = Cached(folder);
            var current = cached != null && cached.IsNewerThan(builtIn) ? cached : builtIn;
            var date = newest.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (!newest.IsNewerThan(current))
            {
                log.Add($"USB standards page update check: {current?.LogText} is up to date (newest on GitHub: {newest.ShortSha}, {date})");
                return;
            }
            var files = await DatabaseCheck.DownloadFolderAsync(http, appVersion, newest, StandardsContent.Folder, IsContent, cancel.Token);
            var page = StandardsContent.Read(files);
            Save(newest, files);
            StandardsContent.Current = page;
            log.Add($"USB standards page updated from source (GitHub {newest.ShortSha}, {date})");
        }
        catch (Exception e)
        {
            // Offline, a GitHub error, a file this app cannot show: nothing else observes this task.
            Failed = true;
            log.Add($"USB standards page not updated: {e.Message}");
        }
    }

    // The file and its pictures; the sources they are made with stay on GitHub.
    private static bool IsContent(string path) =>
        path == StandardsContent.FileName || (path.StartsWith("pictures/", StringComparison.Ordinal) && path.EndsWith(".webp", StringComparison.Ordinal));

    private void Save(DatabaseVersion version, IReadOnlyDictionary<string, byte[]> files)
    {
        var target = Path.Combine(folder, version.Sha);
        if (Directory.Exists(target))
        {
            Directory.Delete(target, recursive: true);
        }
        foreach (var (path, bytes) in files)
        {
            var file = Path.Combine(target, DatabaseCheck.SafePath(path));
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, bytes);
        }
        // "current" is written last, so an interrupted download is never read.
        var current = Path.Combine(folder, "current");
        File.WriteAllText(current + ".tmp", (version with { BuiltIn = false }).Format());
        File.Move(current + ".tmp", current, overwrite: true);
        foreach (var old in Directory.GetDirectories(folder).Where(each => Path.GetFileName(each) != version.Sha))
        {
            Directory.Delete(old, recursive: true);
        }
    }
}
