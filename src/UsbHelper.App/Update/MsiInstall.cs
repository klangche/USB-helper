using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using UsbHelper.App.Resources;

namespace UsbHelper.App.Update;

/// <summary>
/// Runs a downloaded .msi that upgrades this install in place (#124) and starts the new version when it is done (#147).
/// The app has quit by then, so the next start reads whether it worked (#1402): a note of the expected version, and
/// Windows Installer's own log.
/// </summary>
public static partial class MsiInstall
{
    /// <summary>When 1, installer/Package.wxs starts USB-helper.exe right after the install (#147).</summary>
    public const string LaunchProperty = "LAUNCHAPPONEXIT";

    /// <summary>Holds the version being installed, until the next start has read it.</summary>
    public const string PendingFile = "installing.txt";

    /// <summary>Windows Installer's log of the last update.</summary>
    public const string LogFile = "install.log";

    /// <summary>
    /// /passive: a progress bar and no questions, so the user sees the update happen. /norestart: if a file is still in
    /// use, Windows replaces it at the next restart instead of restarting the computer itself (/passive alone would).
    /// /l*v: the log that <see cref="TakeFailure"/> reads.
    /// </summary>
    public static ProcessStartInfo StartInfo(string msi) => new("msiexec.exe")
    {
        UseShellExecute = false,
        ArgumentList = { "/i", msi, "/passive", "/norestart", "/l*v", Path.Combine(Path.GetDirectoryName(msi)!, LogFile), $"{LaunchProperty}=1" },
    };

    /// <summary>Notes which version <paramref name="msi"/> installs. A disk that refuses never stops the update.</summary>
    public static void Expect(string msi)
    {
        var folder = Path.GetDirectoryName(msi)!;
        try
        {
            File.Delete(Path.Combine(folder, LogFile)); // an older update's log must not explain this one
            if (Version().Match(Path.GetFileName(msi)) is { Success: true } name)
            {
                File.WriteAllText(Path.Combine(folder, PendingFile), name.Groups[1].Value);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>
    /// Why the last update did not arrive, or null when it did or none was started. Forgets it once read.
    /// </summary>
    /// <param name="current">The version running now.</param>
    public static string? TakeFailure(string folder, string current)
    {
        var pending = Path.Combine(folder, PendingFile);
        try
        {
            if (!File.Exists(pending))
            {
                return null;
            }
            var expected = File.ReadAllText(pending).Trim();
            File.Delete(pending);
            return expected == current ? null : Reason(ReadLog(Path.Combine(folder, LogFile)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // Windows Installer may still hold the log open: it starts the app before it has finished writing.
    private static string ReadLog(string path)
    {
        if (!File.Exists(path))
        {
            return "";
        }
        using var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        return reader.ReadToEnd();
    }

    // The exit code Windows Installer logs, its meaning for the usual ones, and its first error line.
    private static string Reason(string log)
    {
        var code = ExitCode().Matches(log) is [.., var last] ? int.Parse(last.Groups[1].Value, CultureInfo.InvariantCulture) : 0;
        if (code is 0 && log.Contains("requires a system restart", StringComparison.OrdinalIgnoreCase))
        {
            code = 3010;
        }
        var meaning = code switch
        {
            0 when ExitCode().IsMatch(log) => Strings.UpdateInstallOldFiles,
            1602 => Strings.UpdateInstallCancelled,
            1618 => Strings.UpdateInstallBusy,
            1641 or 3010 => Strings.UpdateInstallRestart,
            _ => Strings.UpdateInstallUnfinished,
        };
        if (code != 0)
        {
            meaning += " " + string.Format(CultureInfo.CurrentCulture, Strings.UpdateInstallCode, code);
        }
        return ErrorLine().Match(log) is { Success: true } error ? $"{meaning} {error.Value.Trim()}" : meaning;
    }

    [GeneratedRegex(@"^usb-helper-(.+)-windows-x64\.msi$", RegexOptions.IgnoreCase)]
    private static partial Regex Version();

    [GeneratedRegex(@"MainEngineThread is returning (\d+)")]
    private static partial Regex ExitCode();

    // "Error 1303. ..." as Windows Installer words its own errors.
    [GeneratedRegex(@"\bError [12]\d{3}\.[^\r\n]*")]
    private static partial Regex ErrorLine();
}
