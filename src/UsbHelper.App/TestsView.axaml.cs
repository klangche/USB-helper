using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using UsbHelper.App.ViewModels;

namespace UsbHelper.App;

/// <summary>The tests (#715), shared by the Tests window and the new design's Tests tab; the live log follows new lines.</summary>
public partial class TestsView : UserControl
{
    /// <summary>"Preview" shows the devices, "Duration" the timed run with Speed and Reconnects; "All" (the Tests window) shows both.</summary>
    public static readonly StyledProperty<string> SectionProperty = AvaloniaProperty.Register<TestsView, string>(nameof(Section), "All");

    public string Section
    {
        get => GetValue(SectionProperty);
        set => SetValue(SectionProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == SectionProperty)
        {
            Switch.IsVisible = Section == "Switch";
            // The new design shows choices as highlighted buttons; the classic design keeps its dropdowns.
            foreach (var panel in this.GetLogicalDescendants().OfType<Panel>())
            {
                if (panel.Classes.Contains("v2only"))
                {
                    panel.IsVisible = Section == "Switch";
                }
                else if (panel.Classes.Contains("v1only"))
                {
                    panel.IsVisible = Section != "Switch";
                }
            }
            Apply(Section == "Switch" ? (Switch.SelectedIndex == 0 ? "Preview" : "Duration") : Section);
        }
    }

    private void SwitchChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (Section == "Switch")
        {
            var view = Switch.SelectedIndex == 0 ? "Preview" : "Duration";
            if (view == "Preview" && TopLevel.GetTopLevel(this) is MainWindow { TestRunning: true } main)
            {
                _ = LeaveDuration(main);
                return;
            }
            Apply(view);
            (DataContext as TestsViewModel)?.ShowView(view);
        }
    }

    // Preview stops a running Duration test: stay on the run until the person has said so.
    private async Task LeaveDuration(MainWindow main)
    {
        Dispatcher.UIThread.Post(() => Switch.SelectedIndex = 1);
        if (await main.ConfirmExitTests())
        {
            Dispatcher.UIThread.Post(() => Switch.SelectedIndex = 0);
        }
    }

    private void Apply(string section)
    {
        var preview = section != "Duration";
        var duration = section != "Preview";
        PreviewCard.IsVisible = preview;
        DurationCard.IsVisible = duration;
        IncludeCard.IsVisible = section == "Duration";
        SoundCard.IsVisible = section == "Duration";
        CameraRunCard.IsVisible = section == "Duration";
        ReconnectsCard.IsVisible = duration;
        SpeedCard.IsVisible = duration;
        DriveCard.IsVisible = duration;
    }

    private TestsViewModel? watched;
    private bool attached;
    private TopLevel? window;

    // The end time follows the clock while no test runs.
    private readonly DispatcherTimer clockTick = new() { Interval = TimeSpan.FromSeconds(1) };

    public TestsView()
    {
        InitializeComponent();
        clockTick.Tick += (_, _) =>
        {
            if (DataContext is TestsViewModel { IsIdle: true } model)
            {
                model.RefreshTarget();
            }
        };
        AttachedToVisualTree += (_, _) => clockTick.Start();
        DetachedFromVisualTree += (_, _) => clockTick.Stop();
        DataContextChanged += (_, _) =>
        {
            if (watched != null)
            {
                watched.LiveLog.CollectionChanged -= ScrollToNewest;
            }
            watched = DataContext as TestsViewModel;
            if (watched != null)
            {
                // Over the window, which is still there when the run's time is up on another page.
                watched.AskNotes = found => TestNotesDialog.Ask(window ?? (Visual)this, found);
                var av = watched.Av;
                av.RecordPopup = () => _ = RecordDialog.ShowFor(this, av);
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
        AttachedToVisualTree += (_, _) => window = TopLevel.GetTopLevel(this);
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
        DataContextChanged += (_, _) => (DataContext as TestsViewModel)?.Av.TabShown(attached);
    }

    // After layout, so the new line is measured before scrolling to it.
    private void ScrollToNewest(object? sender, NotifyCollectionChangedEventArgs e) =>
        Dispatcher.UIThread.Post(Live.ScrollToEnd, DispatcherPriority.Background);

    // Saves the kept recording as a WAV file the person picks.
    private async void DownloadRecording(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (DataContext is not TestsViewModel { Av: { } av } || av.RecordingWav() is not { } bytes || TopLevel.GetTopLevel(this) is not { } top)
        {
            return;
        }
        try
        {
            var file = await top.StorageProvider.SaveFilePickerAsync(new Avalonia.Platform.Storage.FilePickerSaveOptions
            {
                Title = UsbHelper.App.Resources.Strings.TestsSaveRecordingTitle,
                SuggestedFileName = "usb-helper-recording.wav",
                DefaultExtension = "wav",
                FileTypeChoices = [new Avalonia.Platform.Storage.FilePickerFileType(UsbHelper.App.Resources.Strings.TestsWavFileType) { Patterns = ["*.wav"] }],
            });
            if (file != null)
            {
                await using var stream = await file.OpenWriteAsync();
                await stream.WriteAsync(bytes);
            }
        }
        catch (Exception ex)
        {
            av.Log?.Invoke(ex.Message);
        }
    }

    // A choice picked in a popup closes the popup.
    // Closed when a list entry is tapped, so picking the entry already chosen closes it too, and opening the list never does.
    private void PickChosen(object? sender, Avalonia.Input.TappedEventArgs e)
    {
        if (e.Source is not Visual source || source.FindAncestorOfType<ListBoxItem>(true) == null)
        {
            return;
        }
        // Which popup holds the list: a real popup window (its root) or, where popups are drawn in the window itself (macOS),
        // the Popup that is the list's logical ancestor. Closed once the click has settled.
        var popup = sender is Visual visual && TopLevel.GetTopLevel(visual) is PopupRoot { Parent: Popup root } ? root : null;
        for (var node = sender as Avalonia.LogicalTree.ILogical; popup == null && node != null; node = node.LogicalParent)
        {
            popup = node as Popup;
        }
        if (popup != null)
        {
            // Closed through its flyout, so the flyout knows it is closed and the button opens it again; shutting the popup behind
            // the flyout's back left the flyout "open", and the next click on the button did nothing.
            Dispatcher.UIThread.Post(() =>
            {
                if (popup.PlacementTarget is Button { Flyout: { } flyout })
                {
                    flyout.Hide();
                }
                else
                {
                    popup.IsOpen = false;
                }
            });
        }
    }

    // The camera box is always centred under the selectors. The live numbers sit beside it when both sides of the centred box have
    // room for them; in a narrower column they go under it, so the box keeps its size and its place.
    private void CameraAreaResized(object? sender, SizeChangedEventArgs e)
    {
        var beside = CameraColumn.Bounds.Width >= 400 + (2 * (12 + 150));
        Grid.SetColumn(CameraBox, beside ? 1 : 0);
        Grid.SetColumnSpan(CameraBox, beside ? 1 : 3);
        Grid.SetColumn(CameraNumbers, beside ? 2 : 0);
        Grid.SetColumnSpan(CameraNumbers, beside ? 1 : 3);
        Grid.SetRow(CameraNumbers, beside ? 0 : 1);
        CameraNumbers.MaxWidth = beside ? 150 : double.PositiveInfinity;
        CameraNumbers.HorizontalAlignment = beside ? Avalonia.Layout.HorizontalAlignment.Left : Avalonia.Layout.HorizontalAlignment.Center;
        CameraNumbers.Margin = beside ? new Thickness(12, 0, 0, 0) : new Thickness(0, 8, 0, 0);
    }
}
