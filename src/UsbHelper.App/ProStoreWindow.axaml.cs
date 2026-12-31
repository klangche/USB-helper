using Avalonia;
using Avalonia.Interactivity;
using UsbHelper.App.ViewModels;

namespace UsbHelper.App;

/// <summary>The Store app's "Get Pro" popup. It closes once Pro is unlocked, and says why when it is not.</summary>
public partial class ProStoreWindow : InAppDialog
{
    public ProStoreWindow()
    {
        InitializeComponent();
    }

    public static void Open(Visual owner, UnlockViewModel unlock)
    {
        unlock.ResetStore();
        var window = new ProStoreWindow { DataContext = unlock };
        EventHandler close = (_, _) => window.Close();
        unlock.Unlocked += close;
        window.Closed += (_, _) => unlock.Unlocked -= close;
        _ = window.ShowDialog(owner);
    }

    private void CloseClick(object? sender, RoutedEventArgs e) => Close();
}
