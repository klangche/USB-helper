using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using UsbHelper.App.ViewModels;

namespace UsbHelper.App;

/// <summary>The new design's shell (side track): sidebar, header, tabs and live line around the shared tree and results.</summary>
public partial class DesignShell : UserControl
{
    public DesignShell()
    {
        InitializeComponent();
        StatusBadge.IsVisible = false;
        if (MotionPolicy.Reduced)
        {
            StatusBadge.Transitions = null;
            // Reduce Motion: no page movement or fade (Controlroom rule 28), the tab simply changes.
            Tabs.PageTransition = null;
        }
        flight.Tick += FlightTick;
        blink.Tick += (_, _) => TreeDot.Opacity = TreeDot.Opacity > 0.5 ? 0.2 : 1;
        MenuBar.IsVisible = !OperatingSystem.IsMacOS();
        Nav.AddHandler(PointerPressedEvent, NavPressed, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        // Refresh: F5 is bound by the main window; this adds Cmd+R on macOS and Ctrl+R on Windows (shown on the button).
        var refreshKey = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
        RefreshKeys.Text = OperatingSystem.IsMacOS() ? "F5 · ⌘R" : "F5 · Ctrl+R";
        KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.R, refreshKey), Command = new RelayCommand(() => (DataContext as MainViewModel)?.RefreshCommand.Execute(null)) });
        // Settings and About are the existing dialogs' content, shown in a tab instead of over the window.
        DataContextChanged += (_, _) =>
        {
            if (DataContext is MainViewModel viewModel)
            {
                WatchStatus(viewModel);
                var settingsPage = new SettingsWindow
                {
                    DataContext = viewModel.Settings,
                    Unlock = viewModel.Unlock,
                    TestPhilosophyFile = viewModel.TestPhilosophyFile,
                    CompareSetupFile = viewModel.CompareSetupFile,
                    Width = double.NaN,
                    MaxWidth = 1000,
                    HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
                };
                HideCloseButtons(settingsPage);
                SettingsHost.Content = settingsPage;
                var aboutPage = new AboutWindow
                {
                    DataContext = new AboutViewModel { Database = viewModel.DatabaseVersion, DatabaseDetail = viewModel.DatabaseMarkerDetail },
                    Width = 460,
                };
                HideCloseButtons(aboutPage);
                AboutHost.Content = aboutPage;
            }
        };
    }

    private bool railChosen;

    // A wide window shows the status panel; a narrow one keeps the slim rail. A click on the arrow decides from then on.
    private void SetRail(bool open)
    {
        RailToggle.IsChecked = open;
        RailOpen.IsVisible = open;
        RailClosed.IsVisible = !open;
        // The arrow points right when the panel can be closed, left when it can be opened.
        RailArrow.Data = Geometry.Parse(open ? "M 3,2 L 7,6 L 3,10" : "M 7,2 L 3,6 L 7,10");
    }

    private void RailToggleClicked(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        railChosen = true;
        SetRail(RailToggle.IsChecked == true);
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (!railChosen)
        {
            SetRail(e.NewSize.Width >= 1300);
        }
    }

    private readonly DispatcherTimer blink = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private int lastRank;

    // The Tree tab's dot blinks when the overall result got worse while another tab is open; opening the Tree tab stops it.
    private void WatchStatus(MainViewModel viewModel)
    {
        lastRank = viewModel.OverallRank;
        viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(MainViewModel.OverallRank))
            {
                return;
            }
            if (viewModel.OverallRank > lastRank && Tabs.SelectedIndex != 0)
            {
                if (MotionPolicy.Reduced)
                {
                    // Reduce Motion: a steady dim dot instead of a blink.
                    TreeDot.Opacity = 0.4;
                }
                else
                {
                    blink.Start();
                }
            }
            lastRank = viewModel.OverallRank;
        };
    }

    private void StopBlinking()
    {
        blink.Stop();
        TreeDot.Opacity = 1;
    }

    // A tab has no dialog to close: the dialogs' Close and Cancel buttons are hidden here.
    private static void HideCloseButtons(Control page) =>
        page.Loaded += (_, _) =>
        {
            foreach (var button in page.GetVisualDescendants().OfType<Button>().Where(button => button.IsCancel))
            {
                button.IsVisible = false;
            }
        };

    /// <summary>Shows the tab with this header (for the CI screenshots); false when there is none.</summary>
    internal bool ShowTab(string header)
    {
        // The old names still work for the screenshots: Tree is Setup as a list, Overview is Setup as a map, About is the end of Settings.
        var map = string.Equals(header, "Overview", StringComparison.OrdinalIgnoreCase);
        var about = string.Equals(header, "About", StringComparison.OrdinalIgnoreCase);
        if (string.Equals(header, "Tree", StringComparison.OrdinalIgnoreCase) || map)
        {
            header = "Setup";
        }
        else if (about)
        {
            header = "Settings";
        }
        var item = Tabs.Items.OfType<TabItem>().FirstOrDefault(tab => string.Equals(tab.Header?.ToString(), header, StringComparison.OrdinalIgnoreCase));
        if (item == null)
        {
            return false;
        }
        Tabs.SelectedItem = item;
        if (header == "Setup")
        {
            (map ? MapChoice : ListChoice).IsChecked = true;
        }
        else if (about)
        {
            AboutHeading.BringIntoView();
        }
        return true;
    }

    private byte[]? treeShot;
    private ExportOptions? exportOptions;

    // The window as it looks on the Tree tab, taken when the sidebar is clicked there, so an export's screenshot shows the tree.
    private void NavPressed(object? sender, PointerPressedEventArgs e)
    {
        if (Tabs.SelectedIndex == 0 && TopLevel.GetTopLevel(this) is MainWindow window)
        {
            treeShot = window.TakeScreenshot();
        }
        if (Tabs.SelectedIndex == 0 && Results.FindControl<Border>("OverallBanner") is { IsVisible: true } banner)
        {
            bannerSpot = banner.TranslatePoint(default, this);
        }
    }

    private Point? bannerSpot;
    private readonly DispatcherTimer flight = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly TranslateTransform flightMove = new();
    private Vector flightOffset;
    private DateTime flightStart;

    private bool flightBack;
    private int lastTab;

    /// <summary>
    /// The overall status bar travels between the Results banner and the top row, only when leaving or returning to Tree
    /// (Controlroom rules 20 and 21): up into the row when Tree is left, back to the banner when Tree is shown again.
    /// </summary>
    private void MoveStatus(bool back)
    {
        flight.Stop();
        StatusBadge.RenderTransform = null;
        StatusBadge.Opacity = 1;
        if (MotionPolicy.Reduced)
        {
            StatusBadge.IsVisible = !back;
            return;
        }
        // Where the banner was on the Tree tab; before the first measurement, about where the Results panel starts.
        var spot = bannerSpot ?? new Point(Math.Max(0, Bounds.Width - 300), 90);
        Dispatcher.UIThread.Post(() =>
        {
            if (back && Results.FindControl<Border>("OverallBanner") is { IsVisible: true } banner && banner.TranslatePoint(default, this) is { } now)
            {
                spot = now;
            }
            if (StatusBadge.TranslatePoint(default, this) is not { } home)
            {
                StatusBadge.IsVisible = !back;
                return;
            }
            flightBack = back;
            flightOffset = spot - home;
            flightStart = DateTime.UtcNow;
            StatusBadge.RenderTransform = flightMove;
            StatusBadge.IsVisible = true;
            flightMove.X = back ? 0 : flightOffset.X;
            flightMove.Y = back ? 0 : flightOffset.Y;
            StatusBadge.Opacity = back ? 1 : 0;
            flight.Start();
        }, DispatcherPriority.Background);
    }

    // One handler for the whole life of the shell: each move just restarts the timer.
    private void FlightTick(object? sender, EventArgs args)
    {
        var t = Math.Min(1, (DateTime.UtcNow - flightStart).TotalMilliseconds / 250);
        var rest = Math.Pow(1 - t, 3);
        var along = flightBack ? 1 - rest : rest;
        flightMove.X = flightOffset.X * along;
        flightMove.Y = flightOffset.Y * along;
        StatusBadge.Opacity = flightBack ? rest : 1 - rest;
        if (t >= 1)
        {
            flight.Stop();
            StatusBadge.RenderTransform = null;
            StatusBadge.Opacity = 1;
            StatusBadge.IsVisible = !flightBack;
        }
    }

    // The Export tab: the export choices inline, instead of a popup. A new set of choices each time it opens.
    private void ShowExport(MainViewModel viewModel, MainWindow window)
    {
        exportOptions?.Close();
        var options = exportOptions = new ExportOptions(viewModel);
        var form = new ExportWindow { DataContext = options, Width = double.NaN, MaxWidth = 800, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch };
        HideCloseButtons(form);
        // The export parts are highlighted buttons here, like the other choices in this design.
        form.Loaded += (_, _) =>
        {
            foreach (var box in form.GetVisualDescendants().OfType<CheckBox>())
            {
                box.Classes.Add("chip");
                box.Margin = new Thickness(0, 0, 8, 6);
                box.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
            }
        };
        ExportHost.Content = form;
        form.Chosen += async action =>
        {
            if (action is { } chosen)
            {
                await window.RunExport(viewModel, options, chosen, treeShot ?? window.TakeScreenshot());
                ExportResultLine.Text = window.ExportResultText;
            }
            else
            {
                Tabs.SelectedIndex = 0;
            }
        };
    }

    // The overview is drawn from the current tree each time its tab opens.
    // Confirm with one short pulse on the control that was used (Controlroom rule 19, at most micro_ms).
    private void RefreshPulse(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (MotionPolicy.Reduced)
        {
            return;
        }
        RefreshLabel.Opacity = 0.3;
        var reset = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        reset.Tick += (_, _) =>
        {
            reset.Stop();
            RefreshLabel.Opacity = 1;
        };
        reset.Start();
    }

    private void TabChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (e.Source != Tabs)
        {
            return;
        }
        // The selectors only on Tree; elsewhere the overall status bar takes their row.
        var tab = Tabs.SelectedIndex;
        var was = lastTab;
        lastTab = tab;
        Judging.IsVisible = tab == 0;
        if (was == 0 && tab != 0)
        {
            MoveStatus(back: false);
        }
        else if (was != 0 && tab == 0)
        {
            MoveStatus(back: true);
        }
        else if (tab != 0)
        {
            // Between the other tabs the bar stays where it is.
            flight.Stop();
            StatusBadge.RenderTransform = null;
            StatusBadge.Opacity = 1;
            StatusBadge.IsVisible = true;
        }
        if (e.Source == Tabs && Tabs.SelectedIndex == 0)
        {
            StopBlinking();
        }
        if (e.Source == Tabs && Tabs.SelectedIndex == 3 && DataContext is MainViewModel exporting && TopLevel.GetTopLevel(this) is MainWindow exportWindow)
        {
            ShowExport(exporting, exportWindow);
        }
        ShowMap();
    }

    // The overview is drawn from the current tree each time the Map is shown.
    private void ShowMap()
    {
        if (Tabs.SelectedIndex == 0 && MapChoice.IsChecked == true && DataContext is MainViewModel { Roots.Count: > 0 } viewModel)
        {
            OverviewHost.Show(viewModel.Overview(), viewModel.Settings.OverviewLayout);
        }
    }

    private void SetupViewChanged(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        var map = MapChoice.IsChecked == true;
        ListView.IsVisible = !map;
        OverviewHost.IsVisible = map;
        ShowMap();
    }
}
