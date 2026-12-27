using System.Diagnostics;

namespace UsbHelper.App.Update;

/// <summary>
/// Replaces this Linux AppImage with a downloaded, verified one and starts it (#1096), as <see cref="MacOsInstall"/> does
/// from a .dmg. A copy that is not an AppImage, or sits in a folder this user cannot write, opens the release page instead.
/// </summary>
public static class LinuxInstall
{
    /// <summary>The AppImage file this app runs from, which its runtime puts in APPIMAGE; null when it is not one.</summary>
    public static string? AppImage => Environment.GetEnvironmentVariable("APPIMAGE") is { Length: > 0 } path ? path : null;

    /// <summary>
    /// $1 the app's process id, $2 the downloaded file, $3 the AppImage, $4 the failure file. Waits for the app to quit,
    /// copies the new file next to the old one and renames it over it, and starts the result. On any failure the old file
    /// stays, the reason goes to the failure file, and the old app starts again.
    /// </summary>
    public const string Script = """
        pid=$1; downloaded=$2; app=$3; failed=$4
        fail() { echo "$1" > "$failed"; }
        while kill -0 "$pid" 2>/dev/null; do sleep 0.2; done
        rm -f "$failed"
        if ! cp "$downloaded" "$app.new" || ! chmod 755 "$app.new"; then
          fail "the new app could not be copied next to $app"
        elif ! mv -f "$app.new" "$app"; then
          fail "$app could not be replaced"
        fi
        rm -f "$app.new" "$downloaded"
        "$app" >/dev/null 2>&1 &
        """;

    /// <summary>The script, run by /bin/sh, for this process, the downloaded file and the AppImage.</summary>
    public static ProcessStartInfo StartInfo(int processId, string downloaded, string app) => new("/bin/sh")
    {
        UseShellExecute = false,
        ArgumentList =
        {
            "-c", Script, "usb-helper-update", processId.ToString(System.Globalization.CultureInfo.InvariantCulture), downloaded, app,
            Path.Combine(Path.GetDirectoryName(downloaded)!, MacOsInstall.FailureFile),
        },
    };

    /// <summary>Why the app cannot replace itself, or null when it can.</summary>
    public static string? CannotReplace(string? appImage)
    {
        if (appImage == null)
        {
            return "the app does not run from an AppImage";
        }
        var folder = Path.GetDirectoryName(Path.GetFullPath(appImage))!;
        var probe = Path.Combine(folder, $".usb-helper-update-{Guid.NewGuid():N}");
        try
        {
            File.WriteAllBytes(probe, []);
            File.Delete(probe);
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return $"{folder} is not writable";
        }
    }
}
