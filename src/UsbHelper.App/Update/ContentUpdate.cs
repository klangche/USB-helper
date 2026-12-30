using System.Globalization;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.Diagnostics;

namespace UsbHelper.App.Update;

/// <summary>
/// The database and the USB standards page both come from the database branch. One request for its newest commit tells
/// whether either can have changed; only then are they checked, folder by folder. GitHub allows 60 requests an hour from
/// one internet address, shared by everyone behind it.
/// </summary>
/// <param name="marker">A file that records the last complete check: next to settings.json.</param>
/// <param name="inUse">What is in use now; a changed value (a lost cache) means checking again.</param>
public sealed class ContentUpdate(
    HttpClient http, string appVersion, string marker, EventLog log, TimeSpan timeout, SettingsViewModel settings,
    DatabaseUpdate database, StandardsUpdate standards, Func<string> inUse)
{
    public static string NextTo(string settingsPath) => Path.Combine(Path.GetDirectoryName(settingsPath)!, "content-checked.txt");

    private Task running = Task.CompletedTask;

    /// <summary>
    /// At start, on Refresh and on "Check for updates". Never throws. Call on the UI thread. An automatic check asks
    /// nothing within <see cref="UpdateCheck.CheckInterval"/> of the last complete one (#1404).
    /// </summary>
    /// <param name="asked">The user chose "Check for updates": always asks.</param>
    public Task CheckAsync(bool asked = false) => running.IsCompleted ? running = RunAsync(asked) : running;

    private async Task RunAsync(bool asked)
    {
        if (!settings.DownloadDatabaseUpdates)
        {
            await database.CheckAtStartAsync(); // says in the log that it is off
            return;
        }
        if (!asked && CheckedRecently())
        {
            log.Add("Database and USB standards page update check: checked less than an hour ago");
            return;
        }
        string head;
        using var cancel = new CancellationTokenSource(timeout);
        try
        {
            var newest = await DatabaseCheck.HeadAsync(http, appVersion, cancel.Token);
            head = newest.Sha;
            if (Read() == Key(head))
            {
                var date = newest.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                log.Add($"Database and USB standards page update check: nothing new on GitHub ({newest.ShortSha}, {date})");
                Mark(head);
                return;
            }
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            log.Add($"Database and USB standards page update check skipped: no answer within {timeout.TotalSeconds.ToString("0.#", CultureInfo.InvariantCulture)} s");
            return;
        }
        catch (Exception e)
        {
            // Offline, a GitHub error or limit, an unexpected answer: nothing else observes this task.
            log.Add($"Database and USB standards page update check skipped: {e.Message}");
            return;
        }
        await Task.WhenAll(database.CheckAsync(), standards.CheckAsync());
        if (database.Failed || standards.Failed)
        {
            return;
        }
        Mark(head);
    }

    // Records a complete check: what was seen and, as the file's time, when.
    private void Mark(string head)
    {
        try
        {
            File.WriteAllText(marker, Key(head));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The next check asks folder by folder again.
        }
    }

    // True when this version checked, with what is in use now, less than CheckInterval ago.
    private bool CheckedRecently()
    {
        if (Read() is not { } key || !key.StartsWith(appVersion + " ", StringComparison.Ordinal)
            || !key.EndsWith(" " + inUse(), StringComparison.Ordinal))
        {
            return false;
        }
        var age = DateTime.UtcNow - File.GetLastWriteTimeUtc(marker);
        return age >= TimeSpan.Zero && age < UpdateCheck.CheckInterval;
    }

    private string Key(string head) => $"{appVersion} {head} {inUse()}";

    private string? Read()
    {
        try
        {
            return File.Exists(marker) ? File.ReadAllText(marker) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
