using Avalonia;
using Avalonia.Interactivity;
using UsbHelper.App.ViewModels;

namespace UsbHelper.App;

/// <summary>The Store app's "Get Pro" popup. It stays open to say that Pro is unlocked, or why it is not.</summary>
public partial class ProStoreWindow : InAppDialog
{
    public ProStoreWindow()
    {
        InitializeComponent();
    }

    public static void Open(Visual owner, UnlockViewModel unlock)
    {
        unlock.ResetStore();
        _ = new ProStoreWindow { DataContext = unlock }.ShowDialog(owner);
    }

    private void CloseClick(object? sender, RoutedEventArgs e) => Close();
}
