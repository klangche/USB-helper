using System.Globalization;
using System.Text.RegularExpressions;

namespace UsbHelper.App.ViewModels;

/// <summary>
/// The log as the Log page lists it: the date once a day, then a time and a short plain line. What is only detail is left
/// out, links too. The saved log and the JSON keep every entry as written.
/// </summary>
internal sealed partial class LogPage
{
    // The start of a line the page leaves out; a line about something that went wrong matches none of these.
    private static readonly string[] Hidden =
    [
        "Installed by", "macOS app;", "Installed as", "Extra features unlocked", "Company:", "Loading database", "Database format",
        "Database loaded", "USB-IF base", "Reading USB devices", "Reading displays", "USB-C ports of", "Hubs of", "USB4 routers of",
        "Finding (", "Tree:", "Device kind", "Database and USB standards page update check: checked",
        "Database and USB standards page update check: nothing new",
    ];

    private string? company;
    private DateTime day;

    /// <summary>The lines for one entry, as the log writes it: none, one, or the date and one.</summary>
    public IEnumerable<string> Add(string entry)
    {
        var parts = Entry().Match(entry);
        // A line without a time carries on the entry above it: the tree, or a long error. The page has the first line only.
        if (!parts.Success || !DateTime.TryParseExact(parts.Groups["time"].Value, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
        {
            yield break;
        }
        if (Short(parts.Groups["text"].Value.TrimEnd()) is not { } text)
        {
            yield break;
        }
        if (time.Date != day)
        {
            day = time.Date;
            yield return time.ToString("dddd d MMMM yyyy", CultureInfo.InvariantCulture);
        }
        yield return $"{time.ToString("HH:mm:ss", CultureInfo.InvariantCulture)}  {text}";
    }

    public void Clear() => (company, day) = (null, default);

    private string? Short(string text)
    {
        if (text.StartsWith("Company: ", StringComparison.Ordinal))
        {
            company = text["Company: ".Length..] is var name && name != "none" ? name : null;
        }
        if (Hidden.Any(start => text.StartsWith(start, StringComparison.Ordinal)) || Guide().IsMatch(text))
        {
            return null;
        }
        if (text.StartsWith("Licensed to: ", StringComparison.Ordinal))
        {
            return text.EndsWith(" none", StringComparison.Ordinal) ? "Pro locked" : company == null ? "Pro unlocked" : $"Pro unlocked for {company}";
        }
        if (Database().Match(text) is { Success: true } database
            && DateTime.TryParseExact(database.Groups[1].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var from))
        {
            return $"Database from {from.ToString("d MMMM", CultureInfo.InvariantCulture)}";
        }
        if (text.StartsWith("Update check: ", StringComparison.Ordinal) && text.Contains(" is up to date", StringComparison.Ordinal))
        {
            return "App is up to date";
        }
        if (Devices().Match(text) is { Success: true } devices)
        {
            var count = devices.Groups[2].Value;
            return $"{Count(devices.Groups[1].Value, "USB controller")}, {(count == "0" ? "no USB devices connected" : Count(count, "USB device"))}";
        }
        // Each display has its own line below the count.
        if (text.StartsWith("Displays read: ", StringComparison.Ordinal))
        {
            return text.EndsWith(" 0", StringComparison.Ordinal) ? "No displays" : null;
        }
        if (Started().Match(text) is { Success: true } started)
        {
            return $"USB-Helper {started.Groups[1].Value} started";
        }
        if (text.StartsWith("New session ", StringComparison.Ordinal))
        {
            return "New session";
        }
        if (text.StartsWith("Results: ", StringComparison.Ordinal))
        {
            return Results(text["Results: ".Length..]);
        }
        return text == "Following USB changes" ? "Watching for USB changes" : Link().Replace(text, "");
    }

    private static string Count(string count, string what) => $"{count} {what}{(count == "1" ? "" : "s")}";

    // "Within limits on: A, measured, macos-intel, windows-amd" reads "Within limits: this computer, macOS, Windows".
    private static string Results(string text) => string.Join("; ", Measured().Replace(text, "this computer").Split("; ").Select(group =>
    {
        var colon = group.IndexOf(": ", StringComparison.Ordinal);
        if (colon < 0)
        {
            return group;
        }
        var names = group[(colon + 2)..].Split(", ").Select(name => name.Split('-')[0] switch
        {
            "macos" => "macOS",
            "windows" => "Windows",
            "linux" => "Linux",
            _ => name,
        }).Distinct();
        return $"{group[..colon].Replace(" on", "", StringComparison.Ordinal).Replace("Same issue", "Issue on", StringComparison.Ordinal)}: {string.Join(", ", names)}";
    }));

    [GeneratedRegex(@"\A(?<time>\d{4}-\d\d-\d\d \d\d:\d\d:\d\d)  (?<text>[^\r\n]*)")]
    private static partial Regex Entry();

    [GeneratedRegex(@"^USB-helper (\S+) started ")]
    private static partial Regex Started();

    [GeneratedRegex(@": using \S*guides/")]
    private static partial Regex Guide();

    [GeneratedRegex(@"^Database in use: .*?(\d{4}-\d\d-\d\d)")]
    private static partial Regex Database();

    [GeneratedRegex(@"^USB devices read: (\d+) controllers, (\d+) devices")]
    private static partial Regex Devices();

    [GeneratedRegex(@"(?<=: |, )[^;:]*?, measured(?=$|;|, )")]
    private static partial Regex Measured();

    [GeneratedRegex(@"\s*\(?https?://\S+")]
    private static partial Regex Link();
}
