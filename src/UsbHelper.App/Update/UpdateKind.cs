using System.Runtime.InteropServices;

namespace UsbHelper.App.Update;

/// <summary>How this app was installed, and so which release asset updates it.</summary>
public enum UpdateKind
{
    /// <summary>Unzipped from the portable zip (#123): an update opens the release page; the user downloads the zip there (#131).</summary>
    Portable,

    /// <summary>Installed by the per-user .msi (#124): updated by running the next .msi.</summary>
    Msi,

    /// <summary>
    /// The macOS app (#163): updated by replacing USB-helper.app from the next .dmg (#450). When it cannot replace itself
    /// (<see cref="MacOsInstall.CannotReplace"/>), an update opens the release page instead.
    /// </summary>
    MacOs,

    /// <summary>
    /// Installed from the Microsoft Store's MSIX (#718, #721): the Store updates it, so the app never checks for, downloads
    /// or installs an app update itself. Database updates (#290) are data and still come from the database branch.
    /// </summary>
    Store,

    /// <summary>
    /// The Linux app, an AppImage: updated by replacing that file with the next one (#1096). A copy that is not an AppImage
    /// (<see cref="LinuxInstall.CannotReplace"/>) opens the release page instead.
    /// </summary>
    Linux,
}

public static class UpdateKinds
{
    /// <summary>The .msi's install folder, below %LOCALAPPDATA% (#124; installer/Package.wxs).</summary>
    public static readonly string MsiFolder = Path.Combine("Programs", "USB-helper");

    /// <summary>
    /// The folder of USB-helper.exe: the parent of the "app" folder the app runs from (#130). Run from source, without an
    /// app folder, the app's own folder.
    /// </summary>
    public static string TopFolder(string baseDirectory)
    {
        var folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(baseDirectory));
        return string.Equals(Path.GetFileName(folder), "app", StringComparison.OrdinalIgnoreCase)
            ? Path.GetDirectoryName(folder)!
            : folder;
    }

    /// <summary>
    /// <see cref="UpdateKind.Store"/> when <paramref name="packaged"/> (<see cref="IsPackaged"/>), else
    /// <see cref="UpdateKind.Msi"/> when <paramref name="topFolder"/> is the .msi's install folder, else portable.
    /// </summary>
    public static UpdateKind For(string topFolder, string localAppData, bool packaged = false) =>
        packaged ? UpdateKind.Store
        : string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(topFolder)),
            Path.GetFullPath(Path.Combine(localAppData, MsiFolder)), StringComparison.OrdinalIgnoreCase)
            ? UpdateKind.Msi
            : UpdateKind.Portable;

    /// <summary>The release asset that updates this install: usb-helper-&lt;version&gt;-windows-x64.zip or .msi, usb-helper-&lt;version&gt;-macos-universal.dmg, USB-helper-linux-&lt;x64 or arm64&gt;.AppImage.</summary>
    public static string AssetName(this UpdateKind kind, string version) => kind switch
    {
        UpdateKind.Msi => $"usb-helper-{version}-windows-x64.msi",
        UpdateKind.MacOs => $"usb-helper-{version}-macos-universal.dmg",
        // No version in the name: the file keeps its name through updates.
        UpdateKind.Linux => $"USB-helper-linux-{(RuntimeInformation.OSArchitecture == Architecture.Arm64 ? "arm64" : "x64")}.AppImage",
        _ => $"usb-helper-{version}-windows-x64.zip",
    };

    /// <summary>True when an update opens the release page instead of downloading and installing it.</summary>
    public static bool OpensReleasePage(this UpdateKind kind) => kind is UpdateKind.Portable;

    /// <summary>True when this process runs inside an MSIX package (#721), which on Windows means the Store's.</summary>
    public static bool IsPackaged()
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }
        // No buffer: a packaged process gets ERROR_INSUFFICIENT_BUFFER, any other APPMODEL_ERROR_NO_PACKAGE.
        uint length = 0;
        return GetCurrentPackageFullName(ref length, IntPtr.Zero) != AppModelErrorNoPackage;
    }

    private const int AppModelErrorNoPackage = 15700;

    [DllImport("kernel32.dll")]
    private static extern int GetCurrentPackageFullName(ref uint packageFullNameLength, IntPtr packageFullName);
}
