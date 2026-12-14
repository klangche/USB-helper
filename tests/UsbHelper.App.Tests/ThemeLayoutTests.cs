using Avalonia.Controls;
using UsbHelper.App.Themes;

namespace UsbHelper.App.Tests;

public class ThemeLayoutTests
{
    [Fact]
    public void Default_theme_uses_the_default_layout() =>
        Assert.Equal(ThemeLayout.Default, AppTheme.Default.Layout);

    [Fact]
    public void A_theme_can_move_the_areas()
    {
        var moved = new ThemeLayout(Dock.Bottom, Dock.Bottom, Dock.Top);
        var theme = AppTheme.Default with { LayoutOverride = moved };
        Assert.Equal(moved, theme.Layout);
    }
}
