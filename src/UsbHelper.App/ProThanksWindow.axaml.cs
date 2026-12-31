using Avalonia;
using Avalonia.Interactivity;
using UsbHelper.App.ViewModels;

namespace UsbHelper.App;

/// <summary>Thank you and congratulations, after Pro is unlocked.</summary>
public partial class ProThanksWindow : InAppDialog
{
    public ProThanksWindow()
    {
        InitializeComponent();
    }

    public static void Open(Visual owner, UnlockViewModel unlock) => _ = new ProThanksWindow { DataContext = unlock }.ShowDialog(owner);

    private void CloseClick(object? sender, RoutedEventArgs e) => Close();
}
