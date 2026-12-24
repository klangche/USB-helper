namespace UsbHelper.App.AvTest;

/// <summary>The system volume of a speaker by its name, the same on Windows, macOS and Linux: read, and set. Null or false when the device has none.</summary>
public static class SystemVolume
{
    public static double? Get(string name) =>
        OperatingSystem.IsWindows() ? UsbHelper.Detection.Windows.WindowsVolume.Get(name)
        : OperatingSystem.IsMacOS() ? UsbHelper.Detection.MacOS.MacVolume.Get(name)
        : OperatingSystem.IsLinux() ? UsbHelper.Detection.Linux.LinuxVolume.Get(name)
        : null;

    public static bool Set(string name, double level) =>
        OperatingSystem.IsWindows() ? UsbHelper.Detection.Windows.WindowsVolume.Set(name, level)
        : OperatingSystem.IsMacOS() ? UsbHelper.Detection.MacOS.MacVolume.Set(name, level)
        : OperatingSystem.IsLinux() && UsbHelper.Detection.Linux.LinuxVolume.Set(name, level);
}
