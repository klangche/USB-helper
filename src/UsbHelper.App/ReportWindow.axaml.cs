using Avalonia.Interactivity;

namespace UsbHelper.App;

/// <summary>The report popup. The dialog result is true to save the report, false to cancel.</summary>
public partial class ReportWindow : InAppDialog
{
    public ReportWindow()
    {
        InitializeComponent();
    }

    private void SaveClick(object? sender, RoutedEventArgs e) => Close(true);

    private void CancelClick(object? sender, RoutedEventArgs e) => Close(false);
}
