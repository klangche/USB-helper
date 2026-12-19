using System.Collections.Specialized;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using UsbHelper.App.ViewModels;

namespace UsbHelper.App;

/// <summary>The event log, shared by the Log window and the new design's Log tab.</summary>
public partial class LogView : UserControl
{
    private LogViewModel? watched;

    public LogView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (watched != null)
            {
                watched.Lines.CollectionChanged -= ScrollToNewest;
            }
            watched = DataContext as LogViewModel;
            if (watched != null)
            {
                watched.Lines.CollectionChanged += ScrollToNewest;
            }
        };
        DetachedFromVisualTree += (_, _) =>
        {
            if (watched != null)
            {
                watched.Lines.CollectionChanged -= ScrollToNewest;
                watched = null;
            }
        };
        AttachedToVisualTree += (_, _) => Entries.ScrollToEnd();
    }

    // After layout, so the new line is measured before scrolling to it.
    private void ScrollToNewest(object? sender, NotifyCollectionChangedEventArgs e) =>
        Dispatcher.UIThread.Post(Entries.ScrollToEnd, DispatcherPriority.Background);

    private void ClearLog(object? sender, RoutedEventArgs e) => (DataContext as LogViewModel)?.Clear();

    private async void ExportLog(object? sender, RoutedEventArgs e)
    {
        if (DataContext is LogViewModel viewModel && await LogWindow.SaveLog(TopLevel.GetTopLevel(this)!, viewModel) is { } result)
        {
            ExportResult.Text = result;
        }
    }
}
