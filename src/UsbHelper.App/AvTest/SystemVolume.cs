namespace UsbHelper.App.AvTest;

/// <summary>The system volume and mute state of a speaker by its name, the same on Windows and macOS. Read only; null when the device has none.</summary>
public static class SystemVolume
{
    public static (double Level, bool Muted)? Get(string name) =>
        OperatingSystem.IsWindows() ? UsbHelper.Detection.Windows.WindowsVolume.Get(name)
        : OperatingSystem.IsMacOS() ? UsbHelper.Detection.MacOS.MacVolume.Get(name)
        : null;
}
