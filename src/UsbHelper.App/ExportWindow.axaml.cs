using Avalonia.Interactivity;

namespace UsbHelper.App;

/// <summary>The export popup. The dialog result is true to save the ticked parts, null to cancel.</summary>
public partial class ExportWindow : InAppDialog
{
    public ExportWindow()
    {
        InitializeComponent();
    }

    private void SaveClick(object? sender, RoutedEventArgs e) => Close(true);

    private void CancelClick(object? sender, RoutedEventArgs e) => Close(null);
}
