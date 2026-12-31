using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using UsbHelper.App.ViewModels;

namespace UsbHelper.App;

/// <summary>The popup a locked Export shows: what Pro is, Get Pro and Close.</summary>
public partial class ProLockedWindow : InAppDialog
{
    private Visual? owner;

    public ProLockedWindow()
    {
        InitializeComponent();
    }

    public static void Open(Visual owner, UnlockViewModel unlock)
    {
        var window = new ProLockedWindow { DataContext = unlock, owner = owner };
        // A build with neither the Store nor a Pro server has nothing to get it with.
        window.FindControl<Button>("GetPro")!.IsVisible = unlock.CanGetStorePro || unlock.CanSignIn;
        _ = window.ShowDialog(owner);
    }

    // The same popup as Get Pro in Settings.
    private void GetProClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is UnlockViewModel unlock && owner != null)
        {
            Close();
            if (unlock.CanGetStorePro)
            {
                ProStoreWindow.Open(owner, unlock);
            }
            else
            {
                _ = ProSignInWindow.Open(owner, unlock);
            }
        }
    }

    private void CloseClick(object? sender, RoutedEventArgs e) => Close();
}
