using Avalonia.Interactivity;
using UsbHelper.App.ViewModels;

namespace UsbHelper.App;

/// <summary>
/// The export popup. The dialog result is <see cref="ExportAction.Save"/> to save the ticked parts,
/// <see cref="ExportAction.Open"/> to open the one ticked part, null to cancel.
/// </summary>
public partial class ExportWindow : InAppDialog
{
    /// <summary>Raised when a button was pressed, with the choice (null for Cancel); the new design's Export tab listens, as it is not shown as a dialog.</summary>
    public event Action<ExportAction?>? Chosen;

    public ExportWindow()
    {
        InitializeComponent();
    }

    private void SaveClick(object? sender, RoutedEventArgs e) => Choose(ExportAction.Save);

    // Ticks every part, then saves.
    private void ExportAllClick(object? sender, RoutedEventArgs e)
    {
        (DataContext as ExportOptions)?.TickAll();
        Choose(ExportAction.Save);
    }

    private void OpenClick(object? sender, RoutedEventArgs e) => Choose(ExportAction.Open);

    private void CancelClick(object? sender, RoutedEventArgs e) => Choose(null);

    private void Choose(ExportAction? action)
    {
        Chosen?.Invoke(action);
        Close(action);
    }
}
