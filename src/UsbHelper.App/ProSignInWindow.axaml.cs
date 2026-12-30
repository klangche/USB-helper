using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using UsbHelper.App.ViewModels;

namespace UsbHelper.App;

/// <summary>The GitHub sign-in popup: the steps and the one-time code. It closes when sign-in ends; closing it cancels.</summary>
public partial class ProSignInWindow : InAppDialog
{
    public ProSignInWindow()
    {
        InitializeComponent();
    }

    public static async Task Open(Visual owner, UnlockViewModel unlock)
    {
        var window = new ProSignInWindow { DataContext = unlock };
        window.Closed += (_, _) => unlock.CancelSignIn();
        _ = window.ShowDialog(owner);
        await unlock.SignInAsync();
        window.Close();
    }

    // The code is on the clipboard before GitHub opens, so it only has to be pasted there.
    private void CopyCodeAndOpenGitHub(object? sender, RoutedEventArgs e)
    {
        if (DataContext is UnlockViewModel { UserCode: { } code } unlock)
        {
            _ = TopLevel.GetTopLevel(this)?.Clipboard?.SetTextAsync(code);
            unlock.OpenGitHubCommand.Execute(null);
        }
    }

    private void CancelClick(object? sender, RoutedEventArgs e) => Close();
}
