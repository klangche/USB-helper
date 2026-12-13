using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace UsbHelper.App.Themes;

/// <summary>The Apple test theme (#756); the class is what lets the compiled XAML be created in code.</summary>
public sealed class AppleTheme : Styles
{
    public AppleTheme() => AvaloniaXamlLoader.Load(this);
}
