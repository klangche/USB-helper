using System.Diagnostics;

namespace UsbHelper.App.Update;

/// <summary>
/// Replaces this macOS app with the one in a downloaded, verified .dmg and starts it (#450), as the .msi does on Windows.
/// A small shell script does it after this app has quit, so no file of the running app changes under it. The .dmg was
/// downloaded by the app itself, not a browser, so the new app carries no quarantine flag for Gatekeeper to check.
/// </summary>
public static class MacOsInstall
{
    /// <summary>The file in the .dmg's folder where the script writes why an install failed; the next start reads it.</summary>
    public const string FailureFile = "last-update-failed.txt";

    /// <summary>
    /// $1 the app's process id, $2 the .dmg, $3 the installed USB-helper.app, $4 the failure file. Waits for the app to
    /// quit, copies the new app next to the old one, swaps them, and opens the result. Each step runs only when the one
    /// before worked; on any failure the old app stays, the reason goes to the failure file, and the old app opens again.
    /// </summary>
    public const string Script = """
        pid=$1; dmg=$2; app=$3; failed=$4
        fail() { echo "$1" > "$failed"; }
        while kill -0 "$pid" 2>/dev/null; do sleep 0.2; done
        rm -f "$failed"
        if ! mount=$(mktemp -d); then
          fail "no temporary folder for the .dmg"
        elif ! hdiutil attach -nobrowse -readonly -noautoopen -mountpoint "$mount" "$dmg" >/dev/null; then
          fail "the downloaded .dmg could not be opened"
        else
          if ! rm -rf "$app.new" "$app.old"; then
            fail "an earlier $app.new or $app.old could not be removed"
          elif ! ditto "$mount/USB-helper.app" "$app.new"; then
            fail "the new app could not be copied next to $app"
          elif ! mv "$app" "$app.old"; then
            fail "$app could not be moved; macOS may ask to allow USB-helper under Privacy & Security > App Management"
          elif ! mv "$app.new" "$app"; then
            mv "$app.old" "$app"
            fail "the new app could not be put in place"
          else
            rm -rf "$app.old"
          fi
          rm -rf "$app.new"
          hdiutil detach "$mount" -quiet || hdiutil detach -force "$mount" -quiet
        fi
        [ -n "$mount" ] && rmdir "$mount" 2>/dev/null
        rm -f "$dmg"
        open "$app"
        """;

    /// <summary>The script, run by /bin/sh, for this process, the downloaded .dmg and the installed app.</summary>
    public static ProcessStartInfo StartInfo(int processId, string dmg, string app) => new("/bin/sh")
    {
        UseShellExecute = false,
        ArgumentList =
        {
            "-c", Script, "usb-helper-update", processId.ToString(System.Globalization.CultureInfo.InvariantCulture), dmg, app,
            Path.Combine(Path.GetDirectoryName(dmg)!, FailureFile),
        },
    };

    /// <summary>Why the last install from <paramref name="folder"/> failed, or null; the file is deleted once read.</summary>
    public static string? TakeFailure(string folder)
    {
        var path = Path.Combine(folder, FailureFile);
        try
        {
            var reason = File.ReadAllText(path).Trim();
            File.Delete(path);
            return reason.Length > 0 ? reason : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// The USB-helper.app this app runs from: the nearest folder above <paramref name="baseDirectory"/> (the app's
    /// Contents/Resources/&lt;runtime&gt; folder) named *.app; null when it runs from elsewhere, such as a build folder.
    /// </summary>
    public static string? Bundle(string baseDirectory)
    {
        for (var folder = new DirectoryInfo(baseDirectory); folder != null; folder = folder.Parent)
        {
            if (folder.Name.EndsWith(".app", StringComparison.OrdinalIgnoreCase))
            {
                return folder.FullName;
            }
        }
        return null;
    }

    /// <summary>
    /// Why this app cannot replace itself, or null when it can: it runs from an app bundle, and the bundle's folder (such
    /// as /Applications) is writable for this user, where the script puts the new app before the swap.
    /// </summary>
    public static string? CannotReplace(string? bundle)
    {
        if (bundle == null)
        {
            return "the app does not run from USB-helper.app";
        }
        var folder = Path.GetDirectoryName(bundle)!;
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
