using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using UsbHelper.App.ViewModels;

namespace UsbHelper.App;

/// <summary>The tests (#715), shared by the Tests window and the new design's Tests tab; the live log follows new lines.</summary>
public partial class TestsView : UserControl
{
    private TestsViewModel? watched;
    private bool attached;

    public TestsView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (watched != null)
            {
                watched.LiveLog.CollectionChanged -= ScrollToNewest;
            }
            watched = DataContext as TestsViewModel;
            if (watched != null)
            {
                watched.LiveLog.CollectionChanged += ScrollToNewest;
            }
        };
        DetachedFromVisualTree += (_, _) =>
        {
            if (watched != null)
            {
                watched.LiveLog.CollectionChanged -= ScrollToNewest;
                watched = null;
            }
        };
        AttachedToVisualTree += (_, _) => Live.ScrollToEnd();
        // The camera's own picture shows while this tab is (#919).
        AttachedToVisualTree += (_, _) =>
        {
            attached = true;
            (DataContext as TestsViewModel)?.Av.TabShown(true);
        };
        DetachedFromVisualTree += (_, _) =>
        {
            attached = false;
            (DataContext as TestsViewModel)?.Av.TabShown(false);
        };
        DataContextChanged += (_, _) =>
        {
            if (DataContext is TestsViewModel tests)
            {
                tests.Av.Ask = async kind => TopLevel.GetTopLevel(this) is Visual owner && await new AvConsentWindow(kind).ShowDialog<bool?>(owner) == true;
                tests.Av.TabShown(attached);
            }
        };
    }

    // After layout, so the new line is measured before scrolling to it.
    private void ScrollToNewest(object? sender, NotifyCollectionChangedEventArgs e) =>
        Dispatcher.UIThread.Post(Live.ScrollToEnd, DispatcherPriority.Background);
}
