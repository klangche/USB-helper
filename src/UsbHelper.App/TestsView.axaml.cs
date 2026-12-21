using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;
using Avalonia.Threading;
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
            Apply(Switch.SelectedIndex == 0 ? "Preview" : "Duration");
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
        ReconnectsCard.IsVisible = duration;
        SpeedCard.IsVisible = duration;
        DriveCard.IsVisible = duration;
    }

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
                watched.AskNotes = () => TestNotesDialog.Ask(this);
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

    // A choice picked in a popup closes the popup.
    private void PickChosen(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is Visual visual && TopLevel.GetTopLevel(visual) is PopupRoot { Parent: Popup popup })
        {
            popup.IsOpen = false;
        }
    }
}
