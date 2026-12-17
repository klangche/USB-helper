using Avalonia.Interactivity;

namespace UsbHelper.App;

/// <summary>Asks whether the last test run goes into the PDF (#906). The dialog result is true to include it, false to leave it out, null to cancel.</summary>
public partial class TestsRunWindow : InAppDialog
{
    public TestsRunWindow()
    {
        InitializeComponent();
    }

    public TestsRunWindow(string question)
        : this()
    {
        Question.Text = question;
    }

    private void IncludeClick(object? sender, RoutedEventArgs e) => Close(true);

    private void LeaveOutClick(object? sender, RoutedEventArgs e) => Close(false);

    private void CancelClick(object? sender, RoutedEventArgs e) => Close(null);
}
