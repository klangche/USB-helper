namespace UsbHelper.App.Settings;

/// <summary>
/// An app icon that ships with the app and can be picked in Settings. <see cref="Ico"/> is the window and taskbar icon
/// in Assets; <see cref="Dock"/> is the macOS Dock picture (a PNG with the Mac margin), null for the bundle's own.
/// </summary>
public sealed record BuiltInIcon(string Id, string Name, string Ico, string? Dock)
{
    /// <summary>
    /// The first is the default. To add one (only our own art, or art we have permission for): put its .ico and Dock PNG
    /// in Assets, list both as AvaloniaResource in the project file and add it here. The picker shows from two icons.
    /// </summary>
    public static IReadOnlyList<BuiltInIcon> All { get; } = [new("Standard", "Standard", "usb-helper.ico", null)];
}
