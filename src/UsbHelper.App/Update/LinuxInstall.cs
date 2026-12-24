using System.Diagnostics;

namespace UsbHelper.App.Update;

/// <summary>
/// Replaces this Linux app with the one in a downloaded, verified .tar.gz and starts it (#1096), as
/// <see cref="MacOsInstall"/> does from a .dmg. Only the folder release/linux/install.sh made is replaced; any other copy
/// opens the release page instead.
/// </summary>
public static class LinuxInstall
{
    /// <summary>The file install.sh puts in the folder it installs to.</summary>
    public const string Marker = ".installed-by-script";

    /// <summary>
    /// $1 the app's process id, $2 the .tar.gz, $3 the installed folder, $4 the failure file, $5 the marker. Waits for the
    /// app to quit, unpacks the new one next to the old one, swaps them, and starts the result. On any failure the old app
    /// stays, the reason goes to the failure file, and the old app starts again.
    /// </summary>
    public const string Script = """
        pid=$1; package=$2; app=$3; failed=$4; marker=$5
        fail() { echo "$1" > "$failed"; }
        while kill -0 "$pid" 2>/dev/null; do sleep 0.2; done
        rm -f "$failed"
        if ! rm -rf "$app.new" "$app.old"; then
          fail "an earlier $app.new or $app.old could not be removed"
        elif ! mkdir "$app.new" || ! tar -xzf "$package" -C "$app.new" --strip-components=1; then
          fail "the new app could not be unpacked next to $app"
        elif [ ! -x "$app.new/UsbHelper" ] || ! touch "$app.new/$marker"; then
          fail "the downloaded package holds no USB-helper"
        elif ! mv "$app" "$app.old"; then
          fail "$app could not be moved"
        elif ! mv "$app.new" "$app"; then
          mv "$app.old" "$app"
          fail "the new app could not be put in place"
        else
          rm -rf "$app.old"
        fi
        rm -rf "$app.new"
        rm -f "$package"
        "$app/UsbHelper" >/dev/null 2>&1 &
        """;

    /// <summary>The script, run by /bin/sh, for this process, the downloaded .tar.gz and the installed folder.</summary>
    public static ProcessStartInfo StartInfo(int processId, string package, string app) => new("/bin/sh")
    {
        UseShellExecute = false,
        ArgumentList =
        {
            "-c", Script, "usb-helper-update", processId.ToString(System.Globalization.CultureInfo.InvariantCulture), package, app,
            Path.Combine(Path.GetDirectoryName(package)!, MacOsInstall.FailureFile), Marker,
        },
    };

    /// <summary>Why this app cannot replace itself, or null when it can.</summary>
    public static string? CannotReplace(string baseDirectory)
    {
        var folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(baseDirectory));
        if (!File.Exists(Path.Combine(folder, Marker)))
        {
            return "the app was not installed by install.sh";
        }
        var parent = Path.GetDirectoryName(folder)!;
        var probe = Path.Combine(parent, $".usb-helper-update-{Guid.NewGuid():N}");
        try
        {
            File.WriteAllBytes(probe, []);
            File.Delete(probe);
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return $"{parent} is not writable";
        }
    }
}
