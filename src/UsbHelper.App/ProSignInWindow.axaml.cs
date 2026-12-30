using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using UsbHelper.App.ViewModels;

namespace UsbHelper.App;

/// <summary>
/// The GitHub sign-in popup: the steps and the one-time code. It closes once Pro is unlocked, and says why when it is not;
/// closing it cancels.
/// </summary>
public partial class ProSignInWindow : InAppDialog
{
    // After "Get a new code" or "Try again" the new code is copied and GitHub opened as soon as it arrives.
    private bool openWhenReady;

    public ProSignInWindow()
    {
        InitializeComponent();
    }

    public static async Task Open(Visual owner, UnlockViewModel unlock)
    {
        var window = new ProSignInWindow { DataContext = unlock };
        PropertyChangedEventHandler ready = (_, e) =>
        {
            if (e.PropertyName == nameof(UnlockViewModel.UserCode) && window.openWhenReady && unlock.UserCode != null)
            {
                window.openWhenReady = false;
                window.CopyAndOpen();
            }
        };
        unlock.PropertyChanged += ready;
        window.Closed += (_, _) =>
        {
            unlock.PropertyChanged -= ready;
            unlock.CancelSignIn();
        };
        _ = window.ShowDialog(owner);
        await window.SignInAsync(unlock);
    }

    private async Task SignInAsync(UnlockViewModel unlock)
    {
        await unlock.SignInAsync();
        if (unlock.FeaturesUnlocked)
        {
            Close();
        }
    }

    // The code is on the clipboard before GitHub opens, so it only has to be pasted there.
    private void CopyAndOpen()
    {
        if (DataContext is UnlockViewModel { UserCode: { } code } unlock)
        {
            _ = TopLevel.GetTopLevel(this)?.Clipboard?.SetTextAsync(code);
            unlock.OpenGitHubCommand.Execute(null);
        }
    }

    private void GetProClick(object? sender, RoutedEventArgs e) => CopyAndOpen();

    private void RetryClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is UnlockViewModel unlock)
        {
            openWhenReady = true;
            _ = SignInAsync(unlock);
        }
    }

    private void CancelClick(object? sender, RoutedEventArgs e) => Close();
}
