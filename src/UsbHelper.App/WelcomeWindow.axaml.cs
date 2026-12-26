using Avalonia.Interactivity;

namespace UsbHelper.App;

/// <summary>
/// The welcome popup: how the app is used. Shown at the first start and from Settings. The result is one of the
/// <see cref="Settings.AppSettings.Usage"/> values, or null when closed without a choice.
/// </summary>
public partial class WelcomeWindow : InAppDialog
{
    public WelcomeWindow()
    {
        InitializeComponent();
    }

    private void PersonalClick(object? sender, RoutedEventArgs e) => Close(Settings.AppSettings.PersonalUsage);

    private void ProAvClick(object? sender, RoutedEventArgs e) => Close(Settings.AppSettings.ProAvUsage);

    private void FullClick(object? sender, RoutedEventArgs e) => Close(Settings.AppSettings.FullUsage);
}
