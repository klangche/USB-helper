using Avalonia.Interactivity;

namespace UsbHelper.App;

internal enum CloseChoice
{
    Close,
    Minimize,
}

/// <summary>Asked when the person closes the main window: close or minimize; the result is null when neither.</summary>
public partial class CloseChoiceWindow : InAppDialog
{
    public CloseChoiceWindow()
        : this(false)
    {
    }

    public CloseChoiceWindow(bool testRunning)
    {
        InitializeComponent();
        TestRunning.IsVisible = testRunning;
    }

    /// <summary>The time left of the running test, live.</summary>
    internal void ShowTimeLeft(ViewModels.TestsViewModel tests) => ExitTestsDialog.ShowTimeLeft(this, TimeLeft, tests);

    /// <summary>"Always do this" was ticked.</summary>
    internal bool Always => AlwaysBox.IsChecked == true;

    private void MinimizeClick(object? sender, RoutedEventArgs e) => Close(CloseChoice.Minimize);

    private void CloseClick(object? sender, RoutedEventArgs e) => Close(CloseChoice.Close);
}
