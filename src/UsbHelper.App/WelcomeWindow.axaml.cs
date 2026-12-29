using Avalonia.Interactivity;
using Avalonia.LogicalTree;

namespace UsbHelper.App;

/// <summary>
/// The welcome popup: how the app is used. Shown at the first start and from Settings. The result is one of the
/// <see cref="Settings.AppSettings.Usage"/> values, or null when closed without a choice.
/// </summary>
public partial class WelcomeWindow : InAppDialog
{
    public WelcomeWindow()
        : this(null)
    {
    }

    /// <param name="current">The choice in use, outlined as the chosen one; null when none matches and at the first start.</param>
    public WelcomeWindow(string? current)
    {
        InitializeComponent();
        foreach (var icon in this.GetLogicalDescendants().OfType<KindIconRow>())
        {
            icon.Glyphs = [Enum.Parse<KindGlyph>((string)icon.Tag!)];
        }
        PersonalButton.Classes.Set("chosen", current == Settings.AppSettings.PersonalUsage);
        ProAvButton.Classes.Set("chosen", current == Settings.AppSettings.ProAvUsage);
        MixedButton.Classes.Set("chosen", current == Settings.AppSettings.MixedUsage);
    }

    private void PersonalClick(object? sender, RoutedEventArgs e) => Close(Settings.AppSettings.PersonalUsage);

    private void ProAvClick(object? sender, RoutedEventArgs e) => Close(Settings.AppSettings.ProAvUsage);

    private void MixedClick(object? sender, RoutedEventArgs e) => Close(Settings.AppSettings.MixedUsage);
}
