using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using UsbHelper.App.ViewModels;

namespace UsbHelper.App;

/// <summary>"Version x" in About and Settings: a click puts the number on the clipboard and says "Copied" for a moment.</summary>
public partial class VersionLine : UserControl
{
    private readonly DispatcherTimer hide = new() { Interval = TimeSpan.FromSeconds(1.5) };

    public VersionLine()
    {
        InitializeComponent();
        hide.Tick += (_, _) =>
        {
            hide.Stop();
            Copied.Opacity = 0;
        };
    }

    private async void Copy(object? sender, RoutedEventArgs e)
    {
        if (DataContext is AboutViewModel about && TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
        {
            try
            {
                await clipboard.SetTextAsync(about.Version);
            }
            catch (Exception)
            {
                return; // Another program can hold the clipboard; nothing was copied, so say nothing.
            }
            Copied.Opacity = 1;
            hide.Stop();
            hide.Start();
        }
    }
}
