using System.Diagnostics;

namespace UsbHelper.App.Update;

/// <summary>
/// Replaces this macOS app with the one in a downloaded, verified .dmg and starts it (#450), as the .msi does on Windows.
/// A small shell script does it after this app has quit, so no file of the running app changes under it. The .dmg was
/// downloaded by the app itself, not a browser, so the new app carries no quarantine flag and Gatekeeper does not ask.
/// </summary>
public static class MacOsInstall
{
    /// <summary>
    /// $1 the app's process id, $2 the .dmg, $3 the installed USB-helper.app. Waits for the app to quit, copies the new app
    /// next to the old one, swaps them, and opens the result. On any failure the old app stays, and is opened again.
    /// </summary>
    public const string Script = """
        pid=$1; dmg=$2; app=$3
        while kill -0 "$pid" 2>/dev/null; do sleep 0.2; done
        mount=$(mktemp -d) || { open "$app"; exit 1; }
        if hdiutil attach -nobrowse -readonly -noautoopen -mountpoint "$mount" "$dmg" >/dev/null; then
          rm -rf "$app.new" "$app.old"
          if ditto "$mount/USB-helper.app" "$app.new" && mv "$app" "$app.old"; then
            if mv "$app.new" "$app"; then rm -rf "$app.old"; else mv "$app.old" "$app"; fi
          fi
          rm -rf "$app.new"
          hdiutil detach "$mount" -quiet || hdiutil detach -force "$mount" -quiet
        fi
        rmdir "$mount" 2>/dev/null
        rm -f "$dmg"
        open "$app"
        """;

    /// <summary>The script, run by /bin/sh, for this process, the downloaded .dmg and the installed app.</summary>
    public static ProcessStartInfo StartInfo(int processId, string dmg, string app) => new("/bin/sh")
    {
        UseShellExecute = false,
        ArgumentList = { "-c", Script, "usb-helper-update", processId.ToString(System.Globalization.CultureInfo.InvariantCulture), dmg, app },
    };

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
