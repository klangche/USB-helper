namespace UsbHelper.App.Update;

/// <summary>
/// The app menu entry and icon of a downloaded AppImage, which has neither until someone makes them (#1321). Written at each
/// start, so it follows a moved file. An entry this app did not write, install.sh's too, is never touched.
/// </summary>
public static class LinuxMenuEntry
{
    /// <summary>The line that marks an entry as written by the app; release/linux/install.sh knows it too.</summary>
    public const string Marker = "X-USB-helper-Added=app";

    /// <summary>XDG_DATA_HOME, or ~/.local/share.</summary>
    public static string DataHome => Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } set && Path.IsPathRooted(set)
        ? set
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");

    /// <summary>Writes the entry for <paramref name="appImage"/> with a copy of <paramref name="icon"/>. Returns false when the entry is someone else's.</summary>
    public static bool Write(string appImage, string icon, string dataHome)
    {
        var entry = Path.Combine(dataHome, "applications", "usb-helper.desktop");
        var ours = File.Exists(entry);
        if (ours && !File.ReadLines(entry).Contains(Marker))
        {
            return false;
        }
        var icons = Path.Combine(dataHome, "icons", "hicolor", "scalable", "apps");
        Directory.CreateDirectory(icons);
        // An icon that stands there without our entry is someone else's; a link is never written through.
        var copy = new FileInfo(Path.Combine(icons, "usb-helper.svg"));
        if (copy.LinkTarget == null && (ours || !copy.Exists))
        {
            File.Copy(icon, copy.FullName, overwrite: true);
        }
        Directory.CreateDirectory(Path.GetDirectoryName(entry)!);
        // Written beside and renamed over, and the theme folder's time changed, so a running desktop reads both again.
        File.WriteAllText(entry + ".new", Text(appImage));
        File.Move(entry + ".new", entry, overwrite: true);
        Directory.SetLastWriteTimeUtc(Path.Combine(dataHome, "icons", "hicolor"), DateTime.UtcNow);
        return true;
    }

    /// <summary>The .desktop file. TryExec hides the entry once the AppImage is gone.</summary>
    public static string Text(string appImage) =>
        $"""
        [Desktop Entry]
        Type=Application
        Name=USB-helper
        Comment=Live USB tree and BYOD/BYOM checks
        TryExec={Value(appImage)}
        Exec={Value(Quoted(appImage))}
        Icon=usb-helper
        Terminal=false
        Categories=Utility;System;
        StartupWMClass=UsbHelper
        {Marker}

        """.ReplaceLineEndings("\n");

    // One argument of an Exec line: quoted, with the characters the Desktop Entry Specification reserves escaped.
    private static string Quoted(string path) =>
        "\"" + path.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("`", "\\`").Replace("$", "\\$").Replace("%", "%%") + "\"";

    // A value of type string: a backslash is written twice.
    private static string Value(string value) => value.Replace("\\", "\\\\").Replace("\n", "\\n");
}
