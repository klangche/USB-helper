using Avalonia.Interactivity;

namespace UsbHelper.App;

public partial class AboutWindow : InAppDialog
{
    public AboutWindow()
    {
        InitializeComponent();
    }

    private void CloseWindow(object? sender, RoutedEventArgs e) => Close();
}
