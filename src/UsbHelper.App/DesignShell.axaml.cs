using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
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
        RailSheet.SizeChanged += (_, _) => SoftenEdge();
        Morph.Moved += SoftenEdge;
        // The page card's shadow falls outside the card; the panel the template puts around the page cuts it off.
        Tabs.TemplateApplied += (_, e) =>
        {
            if (e.NameScope.Find<Control>("PART_SelectedContentHost")?.Parent is Control around)
            {
                around.ClipToBounds = false;
            }
        };
        if (!MotionPolicy.Reduced)
        {
            Header.Animate();
            Styles.Add(MainWindow.Motion());
        }
        // The popups in the middle of the window get the same still, soft page behind them as a dialog.
        foreach (var key in new[] { "GuidesFlyout", "SystemsFlyout" })
        {
            if (this.TryFindResource(key, out var found) && found is Avalonia.Controls.Primitives.FlyoutBase flyout)
            {
                flyout.Opened += (_, _) => (TopLevel.GetTopLevel(this) as MainWindow)?.ShowBackdrop(true, dim: true);
                flyout.Closed += (_, _) => (TopLevel.GetTopLevel(this) as MainWindow)?.ShowBackdrop(false);
            }
        }
        // The status panel slides out over the content (Reduce Motion: it just appears).
        if (!MotionPolicy.Reduced)
        {
            StatusRail.Transitions = new Transitions { new DoubleTransition { Property = WidthProperty, Duration = RailMotion, Easing = new SettleEasing() } };
        }
        // The rail states the overall status, so the Results panel does not repeat it as a banner.
        // After the window has shown and taken its size.
        Loaded += (_, _) => DispatcherTimer.RunOnce(Peek, TimeSpan.FromMilliseconds(900));
        Results.Loaded += (_, _) =>
        {
            if (Results.FindControl<Border>("OverallBanner") is { } banner)
            {
                banner.IsVisible = false;
            }
        };
        if (MotionPolicy.Reduced)
        {
            // Reduce Motion: no page movement or fade (Controlroom rule 28), the tab simply changes.
            Tabs.PageTransition = null;
        }
        blink.Tick += (_, _) => TreeDot.Opacity = TreeDot.Opacity > 0.5 ? 0.2 : 1;
        MenuBar.IsVisible = !OperatingSystem.IsMacOS();
        Nav.SelectionChanged += NavChanged;
        Nav.AddHandler(PointerPressedEvent, NavPressed, Avalonia.Interactivity.RoutingStrategies.Tunnel);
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
                    Update = viewModel.Update,
                    TestPhilosophyFile = viewModel.TestPhilosophyFile,
                    CompareSetupFile = viewModel.CompareSetupFile,
                    Width = double.NaN,
                    MaxWidth = 1000,
                    HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
                };
                settingsPage.FindControl<Button>("CloseButton")!.IsVisible = false; // A tab has no dialog to close.
                SettingsHost.Content = settingsPage;
                AboutHost.DataContext = new AboutViewModel { Database = viewModel.DatabaseVersion, DatabaseDetail = viewModel.DatabaseMarkerDetail };
            }
        };
    }

    private static TimeSpan RailMotion => TimeSpan.FromMilliseconds(360) * MotionPolicy.Slowdown;

    // Counts the opens and closes, so a late timer from an earlier close hides nothing.
    private int railMove;

    // While the sheet moves, its content comes and goes with it, softly at the right edge: uncovered, not all at once.
    // As long as the status word still runs in its pipe at that edge, the content below stays left of it.
    private void SoftenEdge()
    {
        var width = RailSheet.Bounds.Width;
        var open = StatusMorph.Openness(width);
        var pipe = Morph.InPipe;
        RailOpen.Opacity = StatusMorph.Step(0.3, 0.65, open);
        RailTitle.Opacity = 0.6 * StatusMorph.Step(0.1, 0.4, open);
        RailTitle.OpacityMask = open < StatusMorph.Full ? StatusMorph.SoftEdge(width - 6, open) : null;
        RailOpen.OpacityMask = open < StatusMorph.Full || pipe > 0 ? StatusMorph.SoftEdge(width - 6 - (28 * pipe), open * (1 - pipe)) : null;
    }

    // The panel starts closed. Open, it lies over the page on every tab and never moves it (owner 2026-12-24): its slot
    // in the layout keeps the closed width, and nothing changes that.
    internal void SetRail(bool open)
    {
        RailToggle.IsChecked = open;
        railMove++;
        // Opening glides to a stop, so nothing is seen moving back; closing keeps its small settle (owner 2026-12-25).
        if (StatusRail.Transitions is [DoubleTransition width, ..])
        {
            width.Easing = open ? new CubicEaseOut() : new SettleEasing();
            width.Duration = RailMotion;
            Morph.Run(open, TimeSpan.FromMilliseconds(360)); // the word runs on the same clock (it slows for recording itself)
        }
        // The content is part of the sheet: it is there while the sheet moves, and gone only when the sheet is in.
        if (open || StatusRail.Transitions == null)
        {
            RailOpen.IsVisible = RailTitle.IsVisible = open;
        }
        else
        {
            var move = railMove;
            DispatcherTimer.RunOnce(() =>
            {
                if (move == railMove)
                {
                    RailOpen.IsVisible = RailTitle.IsVisible = false;
                }
            }, RailMotion);
        }
        RailEdge.IsVisible = open;
        // Open, the panel is wider than its slot and grows leftwards over the content, with a soft shadow.
        StatusRail.Width = open ? 440 : 44;
        if (open)
        {
            StatusRail.BoxShadow = BoxShadows.Parse("-6 10 40 0 #45000000");
        }
        else
        {
            StatusRail.ClearValue(Border.BoxShadowProperty);
        }
        // The arrow points right when the panel can be closed, left when it can be opened.
        RailArrow.Data = Geometry.Parse(open ? "M 3,2 L 7,6 L 3,10" : "M 7,2 L 3,6 L 7,10");
    }

    private void SaveFramesClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => _ = (TopLevel.GetTopLevel(this) as MainWindow)?.SaveFrames();

    private void RailToggleClicked(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        SetRail(RailToggle.IsChecked == true);
    }

    // Once per start and after a welcome card (owner 2026-12-26), a closed rail slides out a few pixels and back, to show
    // that it opens (owner 2026-12-23). It grows
    // over the content inside its slot, so nothing moves. Reduce Motion: no hint.
    internal void Peek()
    {
        if (RailToggle.IsChecked == true || MotionPolicy.Reduced)
        {
            return;
        }
        StatusRail.Width = 56;
        DispatcherTimer.RunOnce(() =>
        {
            if (RailToggle.IsChecked != true)
            {
                StatusRail.Width = 44;
            }
        }, TimeSpan.FromMilliseconds(320));
    }

    // The closed rail is one big button; the arrow's own click never gets here.
    private void RailReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (RailToggle.IsChecked != true && e.InitialPressMouseButton == MouseButton.Left)
        {
            SetRail(true);
        }
    }

    private void RailEdgeReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton == MouseButton.Left)
        {
            SetRail(false);
            e.Handled = true; // or the rail, now closed, would open again
        }
    }

    /// <summary>Whether the open tab can show a camera picture.</summary>
    internal bool ShowsCamera => Tabs.SelectedIndex == 1;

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
        // The old names still work for the screenshots: Tree is Setup as a list, Overview is Setup too, About is the end of Settings.
        var about = string.Equals(header, "About", StringComparison.OrdinalIgnoreCase);
        if (string.Equals(header, "Tree", StringComparison.OrdinalIgnoreCase) || string.Equals(header, "Overview", StringComparison.OrdinalIgnoreCase))
        {
            header = "Setup";
        }
        else if (about)
        {
            header = "Settings";
        }
        else if (string.Equals(header, "Standards", StringComparison.OrdinalIgnoreCase))
        {
            header = "USB standards";
        }
        var item = Tabs.Items.OfType<TabItem>().FirstOrDefault(tab => string.Equals(tab.Header?.ToString(), header, StringComparison.OrdinalIgnoreCase));
        if (item == null)
        {
            return false;
        }
        if (Tabs.Items.IndexOf(item) == 4)
        {
            ExportHost.IsVisible = true; // the pictures show the page itself, also in a locked build
        }
        SetWay(Tabs.Items.IndexOf(item));
        Tabs.SelectedItem = item;
        if (about)
        {
            AboutHeading.BringIntoView();
        }
        return true;
    }

    // Pro removed while Export is open: its page would be empty, so go to where Pro is got.
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (DataContext is MainViewModel viewModel)
        {
            viewModel.Unlock.PropertyChanged += (_, _) =>
            {
                if (Tabs.SelectedIndex == 4 && !viewModel.Unlock.FeaturesUnlocked)
                {
                    ShowPro();
                }
            };
        }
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
    }

    // For the recorded page motion: the header takes the slowed clock the recording runs on.
    internal void Refold()
    {
        if (!MotionPolicy.Reduced)
        {
            Header.Animate();
        }
    }

    // Which way the pages move on the next change.
    private void SetWay(int target)
    {
        if (Tabs.PageTransition is PageMove move)
        {
            move.Down = target > Tabs.SelectedIndex;
        }
    }

    // The sidebar picks the tab. Leaving the Tests tab stops a running Duration test, so that is asked first (#1300).
    private async void NavChanged(object? sender, SelectionChangedEventArgs e)
    {
        var target = Nav.SelectedIndex;
        if (e.Source != Nav || target < 0 || target == Tabs.SelectedIndex)
        {
            return;
        }
        if (Tabs.SelectedIndex == 1 && TopLevel.GetTopLevel(this) is MainWindow { TestRunning: true } window)
        {
            Nav.SelectedIndex = 1;
            if (await window.ConfirmExitTests())
            {
                Nav.SelectedIndex = target;
            }
            return;
        }
        if (target == 4 && DataContext is MainViewModel { Unlock.FeaturesUnlocked: false })
        {
            ShowPro();
            return;
        }
        SetWay(target);
        Tabs.SelectedIndex = target;
    }

    /// <summary>The Pro part of Settings.</summary>
    internal void ShowPro()
    {
        Nav.SelectedIndex = 5;
        Dispatcher.UIThread.Post(() => (SettingsHost.Content as SettingsWindow)?.FindControl<Control>("ProGroup")?.BringIntoView(),
            DispatcherPriority.Background);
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
        window.Frames.Changed = () => ShowFrames(window.Frames);
        ShowFrames(window.Frames);
        form.Chosen += async action =>
        {
            if (action is { } chosen)
            {
                await window.RunExport(viewModel, options, chosen, treeShot ?? window.TakeScreenshot());
                ExportResultLine.Text = window.ExportResultText;
            }
            else
            {
                SetWay(0);
                Tabs.SelectedIndex = 0;
            }
        };
    }

    // Only after the hidden frame overlay has measured something, and until that is deleted.
    private void ShowFrames(FrameMeter frames)
    {
        SaveFramesButton.IsVisible = FramesSummary.IsVisible = FramesRules.IsVisible = frames.HasData;
        FramesSummary.Text = frames.Summary();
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
        Nav.SelectedIndex = Tabs.SelectedIndex;
        // The selectors only on Setup. Elsewhere they fold away and the page takes their room (owner 2026-12-30).
        var judging = Tabs.SelectedIndex == 0;
        Header.Openness = judging ? 1 : 0;
        Judging.IsEnabled = judging;
        Judging.IsHitTestVisible = judging;
        if (e.Source == Tabs && Tabs.SelectedIndex == 0)
        {
            StopBlinking();
        }
        if (e.Source == Tabs && Tabs.SelectedIndex == 4 && DataContext is MainViewModel exporting && TopLevel.GetTopLevel(this) is MainWindow exportWindow)
        {
            ShowExport(exporting, exportWindow);
        }
    }

    // The header choices open as popups in the middle of the content.
    private void OpenGuides(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => OpenCentred("GuidesFlyout");

    private void OpenSystems(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => OpenCentred("SystemsFlyout");

    // The report dialog is drawn in the main window, under any open popup: close the systems popup first so Report is not hidden behind it.
    private void ReportMachineClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => CloseCentred();

    /// <summary>Closes the popups in the middle of the window; they are not a button's own flyout, so a dialog asks for this.</summary>
    internal void CloseCentred()
    {
        foreach (var key in new[] { "GuidesFlyout", "SystemsFlyout" })
        {
            if (this.TryFindResource(key, out var found) && found is Avalonia.Controls.Primitives.FlyoutBase flyout)
            {
                flyout.Hide();
            }
        }
    }

    /// <summary>The Compare against menu, for the README clip.</summary>
    internal void ShowSystems(bool open)
    {
        if (open)
        {
            OpenCentred("SystemsFlyout");
        }
        else
        {
            CloseCentred();
        }
    }

    /// <summary>What the menus in the middle of the window are centred on.</summary>
    internal Visual MenuArea => Tabs;

    /// <summary>What the open Compare against menu draws, or null while it is closed.</summary>
    internal Control? OpenSystemsMenu =>
        this.TryFindResource("SystemsFlyout", out var found) && found is Flyout { IsOpen: true, Content: Control content }
            ? content.FindAncestorOfType<FlyoutPresenter>()
            : null;

    private void OpenCentred(string key)
    {
        if (this.TryFindResource(key, out var found) && found is Avalonia.Controls.Primitives.FlyoutBase flyout)
        {
            flyout.ShowAt(Tabs);
        }
    }
}
