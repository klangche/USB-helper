using Avalonia.Interactivity;
using UsbHelper.App.Resources;

namespace UsbHelper.App;

/// <summary>The offer to report a crash. The dialog result is "report" or "later" (also when it is closed).</summary>
public partial class CrashPromptWindow : InAppDialog
{
    public CrashPromptWindow()
    {
        InitializeComponent();
        CrashTextBlock.Text = ReportKey.Value == null ? Strings.CrashText : Strings.CrashTextEncrypted;
    }

    private void ReportClick(object? sender, RoutedEventArgs e) => Close("report");

    private void NotNowClick(object? sender, RoutedEventArgs e) => Close("later");
}
