using System.Runtime.InteropServices;

namespace UsbHelper.App.Update;

/// <summary>
/// Windows keeps a pinned taskbar button's icon in its icon cache, under the exe's path, which an update does not change:
/// after an update the pin still showed the old icon (#1365). Once per version the .msi install tells the shell that icons
/// changed, which makes it read them again. No shortcut is touched.
/// </summary>
internal static class PinnedIcon
{
    private const int AssociationChanged = 0x08000000; // SHCNE_ASSOCCHANGED, with SHCNF_IDLIST (0) and no items

    /// <summary>Calls <paramref name="refresh"/> unless <paramref name="marker"/> already holds this version.</summary>
    /// <exception cref="IOException">The marker could not be read or written.</exception>
    /// <exception cref="UnauthorizedAccessException">The marker's folder or file is not accessible.</exception>
    public static void RefreshOnce(string marker, string version, Action refresh)
    {
        if (File.Exists(marker) && File.ReadAllText(marker) == version)
        {
            return;
        }
        refresh();
        Directory.CreateDirectory(Path.GetDirectoryName(marker)!);
        File.WriteAllText(marker, version);
    }

    public static void Refresh()
    {
        if (OperatingSystem.IsWindows())
        {
            SHChangeNotify(AssociationChanged, 0, 0, 0);
        }
    }

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(int eventId, uint flags, nint item1, nint item2);
}
