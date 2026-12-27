using System.Diagnostics;

namespace UsbHelper.App.Update;

/// <summary>
/// Replaces this Linux AppImage with a downloaded, verified one and starts it (#1096), as <see cref="MacOsInstall"/> does
/// from a .dmg. A copy that is not an AppImage, or sits in a folder this user cannot write, opens the release page instead.
/// </summary>
public static class LinuxInstall
{
    /// <summary>The AppImage file this app runs from; null when it is not one.</summary>
    public static string? AppImage => Own(Environment.GetEnvironmentVariable("APPIMAGE"), Environment.GetEnvironmentVariable("APPDIR"), AppContext.BaseDirectory);

    /// <summary>
    /// <paramref name="appImage"/> (APPIMAGE), only when this app runs from inside <paramref name="mount"/> (APPDIR). Child
    /// processes inherit both, so an app started from another program's AppImage must never replace that file.
    /// </summary>
    public static string? Own(string? appImage, string? mount, string baseDirectory) =>
        appImage is { Length: > 0 } && mount is { Length: > 0 }
        && Path.GetFullPath(baseDirectory).StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(mount)) + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            ? appImage
            : null;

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
        if ! new=$(mktemp "$app.XXXXXX"); then
          fail "no new file could be made next to $app"
        elif ! cp "$downloaded" "$new" || ! chmod 755 "$new"; then
          fail "the new app could not be copied next to $app"
        elif ! mv -f "$new" "$app"; then
          fail "$app could not be replaced"
        fi
        [ -z "$new" ] || rm -f "$new"
        rm -f "$downloaded"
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
