using Avalonia.Controls;
using Avalonia.Input;
using UsbHelper.App.ViewModels;

namespace UsbHelper.App;

/// <summary>The results of the selected controller, shared by every window that shows them.</summary>
public partial class ResultsArea : UserControl
{
    public ResultsArea() => InitializeComponent();

    // #369: an outcome issue selects its device in the tree.
    private void SelectOutcomeIssue(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control { DataContext: OutcomeIssue issue } && DataContext is MainViewModel viewModel)
        {
            // Opened first: selecting the device builds the results again, and they keep what is open (#406).
            issue.IsOpen = !issue.IsOpen;
            viewModel.SelectDevice(issue.SubjectId);
        }
    }
}
