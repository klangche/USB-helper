using Avalonia.Controls;

namespace UsbHelper.App.Themes;

/// <summary>
/// Where the main window's areas sit (#776), as the edge each is docked to. A theme picks them; the default is the layout the
/// app always had. Later steps add more variants per area (sidebar, hamburger) and let a theme replace an area's template.
/// </summary>
/// <param name="Menu">The menu bar: top or bottom.</param>
/// <param name="Actions">The button row (profile menu, tree/overview switch, Export, Unlock, branding): top or bottom.</param>
/// <param name="Status">The aliveness strip and footer: bottom or top.</param>
public sealed record ThemeLayout(Dock Menu, Dock Actions, Dock Status)
{
    public static ThemeLayout Default { get; } = new(Dock.Top, Dock.Top, Dock.Bottom);
}
