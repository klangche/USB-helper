using Avalonia.Interactivity;

namespace UsbHelper.App;

/// <summary>The offer to report a crash. The dialog result is "report", "never", or "later" (also when it is closed).</summary>
public partial class CrashPromptWindow : InAppDialog
{
    public CrashPromptWindow()
    {
        InitializeComponent();
    }

    private void ReportClick(object? sender, RoutedEventArgs e) => Close("report");

    private void NotNowClick(object? sender, RoutedEventArgs e) => Close("later");

    private void NeverClick(object? sender, RoutedEventArgs e) => Close("never");
}
