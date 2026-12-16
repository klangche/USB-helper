using System.Collections.Specialized;
using Avalonia.Controls;
using Avalonia.Threading;
using UsbHelper.App.ViewModels;

namespace UsbHelper.App;

/// <summary>The tests (#715), shared by the Tests window and the new design's Tests tab; the live log follows new lines.</summary>
public partial class TestsView : UserControl
{
    private TestsViewModel? watched;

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
    }

    // After layout, so the new line is measured before scrolling to it.
    private void ScrollToNewest(object? sender, NotifyCollectionChangedEventArgs e) =>
        Dispatcher.UIThread.Post(Live.ScrollToEnd, DispatcherPriority.Background);
}
