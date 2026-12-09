using System.Collections.Specialized;
using Avalonia.Threading;
using UsbHelper.App.ViewModels;

namespace UsbHelper.App;

/// <summary>The Tests window (#715): not modal, so the app stays in use while the tests run; the tests run on when it closes.</summary>
public partial class TestsWindow : InAppDialog
{
    public TestsWindow()
    {
        InitializeComponent();
    }

    public TestsWindow(TestsViewModel viewModel) : this()
    {
        DataContext = viewModel;
        Opened += (_, _) => Live.ScrollToEnd();
        viewModel.LiveLog.CollectionChanged += ScrollToNewest;
        Closed += (_, _) => viewModel.LiveLog.CollectionChanged -= ScrollToNewest;
    }

    // After layout, so the new line is measured before scrolling to it.
    private void ScrollToNewest(object? sender, NotifyCollectionChangedEventArgs e) =>
        Dispatcher.UIThread.Post(Live.ScrollToEnd, DispatcherPriority.Background);
}
