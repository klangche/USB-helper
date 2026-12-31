using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using UsbHelper.App.Resources;
using UsbHelper.App.Settings;
using UsbHelper.App.Sources;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.Diagnostics;

namespace UsbHelper.App;

public partial class MainWindow : Window, IMainWindowActions, ISourceShell
{
    // Source PDFs are fetched only when an entry is clicked (#333), into sources-cache/ next to settings.json.
    private UsbHelper.Core.Database.SourceOpener? sourceOpener;

    private LogWindow? logWindow;
    private TestsWindow? testsWindow;

    internal FrameMeter Frames { get; }

    /// <summary>Where in-app dialogs open (#634).</summary>
    internal Panel Dialogs => DialogLayer;
    private UpdateWindow? updateWindow;
    private CloseChoiceWindow? closeChoice;
    private WindowState shownState; // what a minimized window goes back to

    public MainWindow()
    {
        InitializeComponent();
        // Refresh: F5 (in the XAML) plus Cmd+R on macOS and Ctrl+R on Windows.
        KeyBindings.Add(new KeyBinding
        {
            Gesture = new KeyGesture(Key.R, OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control),
            Command = new RelayCommand(() => (DataContext as MainViewModel)?.RefreshCommand.Execute(null)),
        });
        // Hidden: the frame-time overlay, for measuring how smooth the animations are on a given computer (#1209).
        Frames = new FrameMeter(this, DesignSwitch,
            e => (DataContext as MainViewModel)?.Note($"Frame overlay turned off: {CrashLog.Scrub(e.ToString())}"));
        KeyBindings.Add(new KeyBinding
        {
            Gesture = new KeyGesture(Key.F, KeyModifiers.Shift | (OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control)),
            Command = new RelayCommand(Frames.Toggle),
        });
        // A monitor connected or removed (#133): Windows sends WM_DISPLAYCHANGE, which Avalonia passes on as this event.
        Screens.Changed += (_, _) => (DataContext as MainViewModel)?.DisplaysChanged();
        Closed += (_, _) => (BrandingLogo.Source as Bitmap)?.Dispose();
        // The person closing the window (its button, Alt+F4) is asked, or gets what they chose before. A real quit never is:
        // Quit, File > Exit, an update and a shutdown close with another reason, or from code.
        Closing += (_, e) =>
        {
            if (!e.IsProgrammatic && e.CloseReason == WindowCloseReason.WindowClosing)
            {
                e.Cancel = KeepOpenOnClose();
            }
        };
        // Minimized, no camera or microphone stays live out of sight.
        PropertyChanged += (_, e) =>
        {
            if (e.Property == WindowStateProperty)
            {
                if (WindowState != WindowState.Minimized)
                {
                    shownState = WindowState;
                }
                (DataContext as MainViewModel)?.Tests.Av.WindowMinimized(WindowState == WindowState.Minimized);
            }
        };
        // Open in-app dialogs close with the window, as owned windows did: the wizard keeps its draft (#637).
        Closing += (_, e) =>
        {
            if (!e.Cancel)
            {
                foreach (var dialog in DialogLayer.GetVisualDescendants().OfType<InAppDialog>().ToList())
                {
                    dialog.Close();
                }
            }
        };
        // A modal in-app dialog blocks the window under it, as an owned window did: its mouse, keys and menus; F5 is
        // refused in ConfirmRefresh, because key bindings run before any key handler.
        DialogLayer.Children.CollectionChanged += (_, _) => BlockUnderModal();
        // A resized window would stretch the picture: it is drawn again once the size has settled.
        var resized = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        resized.Tick += (_, _) =>
        {
            resized.Stop();
            RedrawBackdrop();
        };
        DesignRoot.SizeChanged += (_, _) =>
        {
            resized.Stop();
            resized.Start();
        };
        // And when what it shows changes, such as a system ticked in a popup: every judging says so (OverallText). Waited for
        // shortly, so the page is laid out and several changes make one picture.
        var changed = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(60) };
        changed.Tick += (_, _) =>
        {
            changed.Stop();
            RedrawBackdrop();
        };
        DataContextChanged += (_, _) =>
        {
            if (DataContext is MainViewModel viewModel)
            {
                if (viewModel.Update is { } update)
                {
                    update.MayClose = ConfirmExitTests;
                }
                viewModel.Log.ClearedByUser += Frames.Clear;
                viewModel.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(MainViewModel.OverallText) && BackdropLayer.IsVisible)
                    {
                        changed.Stop();
                        changed.Start();
                    }
                };
            }
        };
        // The picture behind a dialog is drawn again when light and dark change under it, once the colours have faded over.
        ActualThemeVariantChanged += (_, _) => Avalonia.Threading.DispatcherTimer.RunOnce(RedrawBackdrop, TimeSpan.FromMilliseconds(400));
        // #714: every in-app dialog that opens or closes is a log line and a label on the aliveness strip, by its title.
        Action<InAppDialog, bool> dialogs = (dialog, opened) =>
        {
            // The event is static: a window of an earlier headless test (another UI thread) may still hear it, on macOS CI.
            if (CheckAccess() && DataContext is MainViewModel viewModel && dialog.Title is { Length: > 0 } title)
            {
                if (opened)
                {
                    viewModel.Opened(title);
                }
                else
                {
                    viewModel.Closed(title);
                    _ = viewModel.Update?.CheckIfStaleAsync(); // an in-app dialog closed
                }
            }
        };
        InAppDialog.AnyOpenedOrClosed += dialogs;
        Closed += (_, _) => InAppDialog.AnyOpenedOrClosed -= dialogs;
        // The system theme changed while the app runs (#340): the top bar takes that theme's logo, or the name, at once.
        ActualThemeVariantChanged += (_, _) =>
        {
            if (DataContext is MainViewModel viewModel)
            {
                viewModel.Theme = ThemeOf(ActualThemeVariant);
            }
        };
        // Sleep and long sessions (#341): a tick every 30 s notices a clock jump, and activating the window notices an
        // earlier day.
        var sessionTimer = new DispatcherTimer { Interval = SessionWatch.Tick };
        sessionTimer.Tick += (_, _) => (DataContext as MainViewModel)?.SessionTick();
        Opened += (_, _) => sessionTimer.Start();
        Opened += (_, _) => FitToScreen();
        // Asked for before the window shows, Windows keeps a strip above the title row until the window is maximized once.
        Opened += (_, _) =>
        {
            if (TitleRow.IsVisible)
            {
                ExtendClientAreaToDecorationsHint = false;
                ExtendClientAreaToDecorationsHint = true;
            }
        };
        Opened += (_, _) => _ = OfferAtStart();
        Closed += (_, _) => sessionTimer.Stop();
        Activated += (_, _) => (DataContext as MainViewModel)?.SessionActivated();
        // A window (Settings, Tests, Report...) closed and this one is in front again: search for updates if the app is stale.
        Activated += (_, _) => _ = (DataContext as MainViewModel)?.Update?.CheckIfStaleAsync();
        // Drag a report JSON onto the window to look at it (owner 2026-12-22).
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, (_, e) => e.DragEffects = DroppedJson(e) != null && !IsBlocked ? DragDropEffects.Copy : DragDropEffects.None);
        AddHandler(DragDrop.DropEvent, async (_, e) =>
        {
            if (!IsBlocked && DroppedJson(e) is { } dropped)
            {
                await ViewFile(dropped);
            }
        });
        // The menu and the top bar buttons run the view model's commands, which call back here.
        DataContextChanged += (_, _) =>
        {
            if (DataContext is MainViewModel viewModel)
            {
                viewModel.Window = this;
                viewModel.Theme = ThemeOf(ActualThemeVariant);
                ShowBrandingLogo(viewModel);
                ShowDesign(viewModel.UsesDesign, fade: false);
                viewModel.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(MainViewModel.IsViewing))
                    {
                        ShowViewBanner(viewModel.IsViewing);
                    }
                    if (e.PropertyName == nameof(MainViewModel.UsesDesign))
                    {
                        ShowDesign(viewModel.UsesDesign, fade: true);
                    }
                    if (e.PropertyName == nameof(MainViewModel.BrandingLogo))
                    {
                        ShowBrandingLogo(viewModel);
                    }
                    if (e.PropertyName == nameof(MainViewModel.SessionOffer) && viewModel.SessionOffer is { } offer)
                    {
                        ShowSessionOffer(viewModel, offer);
                    }
                };
                if (OperatingSystem.IsMacOS())
                {
                    // macOS shows the menu in the system menu bar, not in the window (#178); Windows keeps the window menu.
                    MenuBar.IsVisible = false;
                    NativeMenu.SetMenu(this, MacNativeMenu.Create(viewModel));
                }
                if (viewModel.Update is { } update)
                {
                    update.PropertyChanged += (_, e) =>
                    {
                        if (e.PropertyName == nameof(UpdateViewModel.IsOffered))
                        {
                            ShowUpdate(update);
                        }
                    };
                }
            }
        };
    }





    private Task<bool>? exitQuestion;

    /// <summary>A Duration test is running, so leaving it is asked about.</summary>
    internal bool TestRunning => DataContext is MainViewModel { Tests.IsRunning: true };

    /// <summary>
    /// Asked before anything that stops a running test (#1300). True when nothing runs or the person chose to exit, and the
    /// test is then stopped. A second ask while the question is up is refused, so one click cannot answer for another.
    /// </summary>
    internal async Task<bool> ConfirmExitTests()
    {
        if (DataContext is not MainViewModel { Tests: { IsRunning: true } tests })
        {
            return true;
        }
        if (exitQuestion != null)
        {
            return false;
        }
        BringUp(); // Asked from the menu while minimized: the question has to be seen.
        exitQuestion = ExitTestsDialog.Ask(this, tests);
        var exit = await exitQuestion;
        exitQuestion = null;
        if (exit)
        {
            tests.Stop();
        }
        return exit || !tests.IsRunning; // A run that ended by itself leaves nothing to stop.
    }

    internal void BringUp()
    {
        if (WindowState == WindowState.Minimized)
        {
            WindowState = shownState;
        }
        Activate();
    }

    // Closes the window, once a running test may be stopped.
    private async Task ExitAsked()
    {
        if (await ConfirmExitTests())
        {
            Close();
        }
    }

    /// <summary>The person asked to close the window: true to keep it open, because it was minimized or is being asked about.</summary>
    internal bool KeepOpenOnClose()
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return false;
        }
        if (viewModel.Settings.ClosesOnClose)
        {
            if (!viewModel.Tests.IsRunning)
            {
                return false;
            }
            _ = ExitAsked();
            return true;
        }
        if (viewModel.Settings.MinimizesOnClose)
        {
            WindowState = WindowState.Minimized;
        }
        else
        {
            // Closed from the taskbar while minimized: the question has to be seen.
            if (WindowState == WindowState.Minimized)
            {
                WindowState = shownState;
            }
            Activate();
            if (closeChoice == null)
            {
                _ = AskOnClose(viewModel);
            }
        }
        return true;
    }

    private async Task AskOnClose(MainViewModel viewModel)
    {
        closeChoice = new CloseChoiceWindow(viewModel.Tests.IsRunning);
        closeChoice.ShowTimeLeft(viewModel.Tests);
        var choice = await closeChoice.ShowDialog<CloseChoice?>(this);
        var always = closeChoice.Always;
        closeChoice = null;
        if (choice == null)
        {
            return; // Esc or the popup's close button: nothing happens.
        }
        if (always)
        {
            viewModel.Settings.ClosesOnClose = choice == CloseChoice.Close;
            viewModel.Settings.MinimizesOnClose = choice == CloseChoice.Minimize;
        }
        if (choice == CloseChoice.Close)
        {
            if (viewModel.Tests.IsRunning)
            {
                viewModel.Tests.Stop(); // The popup said so.
            }
            Close();
        }
        else
        {
            WindowState = WindowState.Minimized;
        }
    }

    /// <summary>The logo theme of <paramref name="variant"/>: dark for the dark variant, light for anything else (#340).</summary>
    internal static LogoTheme ThemeOf(ThemeVariant variant) => variant == ThemeVariant.Dark ? LogoTheme.Dark : LogoTheme.Light;

    // Read into memory, so the file is not held open and the next logo import can replace it. A file that cannot be
    // read shows no logo.
    private void ShowBrandingLogo(MainViewModel viewModel)
    {
        var old = BrandingLogo.Source as Bitmap;
        BrandingLogo.Source = null;
        old?.Dispose();
        if (viewModel.BrandingLogo is not { } path)
        {
            return;
        }
        try
        {
            using var stream = new MemoryStream(File.ReadAllBytes(path));
            BrandingLogo.Source = new Bitmap(stream);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    private bool IsBlocked => DialogLayer.Children.Any(frame => frame.Classes.Contains(InAppDialog.ModalClass));

    // The dimmed layer takes the mouse, and Tab cycles inside the dialog; the menu (Alt, access keys) is the way out left.
    private void BlockUnderModal()
    {
        var blocked = IsBlocked;
        MenuBar.IsEnabled = !blocked;
        if (titleMenu != null)
        {
            titleMenu.IsEnabled = !blocked;
        }
        // The window under a modal dialog (settings, the overview, the export) is blurred, besides the dim layer. The classic
        // design blurs the window itself; the new design shows one still, soft picture of its page.
        WindowContent.Effect = blocked ? new Avalonia.Media.BlurEffect { Radius = 6 } : null;
        ShowBackdrop(blocked);
        // macOS shows the menu in the system menu bar, outside the window (#178).
        foreach (var item in NativeMenu.GetMenu(this)?.Items.OfType<NativeMenuItem>() ?? Enumerable.Empty<NativeMenuItem>())
        {
            item.IsEnabled = !blocked;
        }
    }

    /// <summary>
    /// The new design's soft page behind a dialog or a centred popup; <paramref name="dim"/> for a popup, which has no dim
    /// layer of its own. Not on the Tests tab: it can show a camera, and a camera picture is never left still (owner 2026-12-22).
    /// </summary>
    internal void ShowBackdrop(bool show, bool dim = false)
    {
        show &= DesignRoot.IsVisible && !DesignRoot.ShowsCamera;
        if (show && !BackdropLayer.IsVisible)
        {
            BackdropImage.Transitions = null;
            BackdropImage.Opacity = 1;
            BackdropImage.Source = Backdrop.Of(DesignRoot);
            BackdropDim.IsVisible = dim;
            // Without the transition here, or the drop to 0 would fade too and the fade in would start from where it was.
            BackdropLayer.Transitions = null;
            BackdropLayer.Opacity = MotionPolicy.Reduced ? 1 : 0;
            BackdropLayer.IsVisible = true;
            if (!MotionPolicy.Reduced)
            {
                BackdropLayer.Transitions = [new Avalonia.Animation.DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(180) * MotionPolicy.Slowdown }];
                Avalonia.Threading.Dispatcher.UIThread.Post(() => BackdropLayer.Opacity = 1);
            }
        }
        else if (!show && !IsBlocked)
        {
            HideBackdrop();
        }
    }

    private void HideBackdrop()
    {
        BackdropLayer.IsVisible = false;
        (BackdropOld.Source as Bitmap)?.Dispose();
        BackdropOld.Source = null;
        (BackdropImage.Source as Bitmap)?.Dispose();
        BackdropImage.Source = null;
    }

    // The new picture fades in over the old one (Reduce Motion: it just replaces it).
    private void RedrawBackdrop()
    {
        if (!BackdropLayer.IsVisible)
        {
            return;
        }
        var fresh = Backdrop.Of(DesignRoot);
        (BackdropOld.Source as Bitmap)?.Dispose();
        BackdropOld.Source = BackdropImage.Source;
        BackdropImage.Transitions = null;
        BackdropImage.Opacity = MotionPolicy.Reduced ? 1 : 0;
        BackdropImage.Source = fresh;
        if (!MotionPolicy.Reduced)
        {
            BackdropImage.Transitions = [new Avalonia.Animation.DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(180) }];
            Avalonia.Threading.Dispatcher.UIThread.Post(() => BackdropImage.Opacity = 1);
        }
    }

    internal static Avalonia.Markup.Xaml.Styling.StyleInclude Motion() =>
        new(new Uri("avares://UsbHelper/")) { Source = new Uri("avares://UsbHelper/V2Motion.axaml") };

    // The update popup (#131) is open exactly while the update model offers something.
    private void ShowUpdate(UpdateViewModel update)
    {
        if (update.IsOffered && updateWindow == null)
        {
            updateWindow = new UpdateWindow { DataContext = update };
            updateWindow.Closed += (_, _) =>
            {
                updateWindow = null;
                if (update.IsBusy)
                {
                    update.Cancel.Execute(null); // the app closes while it downloads
                }
                else if (update.IsOffered)
                {
                    update.Skip.Execute(null); // closed with the close button or Esc
                }
            };
            _ = updateWindow.ShowDialog(this);
        }
        else if (!update.IsOffered)
        {
            updateWindow?.Close();
        }
    }

    /// <summary>Saves the frame overlay's kept rows (#1209).</summary>
    internal async Task SaveFrames()
    {
        // Taken before the dialog opens: a countdown may delete the data while it is open.
        var csv = Frames.Csv();
        try
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                SuggestedFileName = "usb-helper-frames.csv",
                FileTypeChoices = [new FilePickerFileType("CSV") { Patterns = ["*.csv"] }],
            });
            if (file == null)
            {
                return;
            }
            await using var stream = await file.OpenWriteAsync();
            stream.SetLength(0);
            await stream.WriteAsync(Encoding.UTF8.GetBytes(csv));
            Frames.Saved();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            (DataContext as MainViewModel)?.Note($"Frame data was not saved: {CrashLog.Scrub(e.Message)}");
        }
    }

    async void IMainWindowActions.ExportLog()
    {
        if (DataContext is MainViewModel viewModel && await LogWindow.SaveLog(this, viewModel.Log) is { } result)
        {
            ExportResult.Text = result;
        }
    }

    void IMainWindowActions.ShowSettings()
    {
        if (DataContext is MainViewModel viewModel)
        {
            _ = new SettingsWindow { DataContext = viewModel.Settings, Unlock = viewModel.Unlock, Update = viewModel.Update, TestPhilosophyFile = viewModel.TestPhilosophyFile, CompareSetupFile = viewModel.CompareSetupFile }.ShowDialog(this);
        }
    }

    void IMainWindowActions.ShowPro()
    {
        if (this.GetVisualDescendants().OfType<DesignShell>().FirstOrDefault() is { IsEffectivelyVisible: true } shell)
        {
            shell.ShowPro();
        }
        else
        {
            ((IMainWindowActions)this).ShowSettings();
        }
    }

    void IMainWindowActions.ShowUnlock()
    {
        if (DataContext is MainViewModel viewModel)
        {
            UnlockWindow.Open(this, viewModel.Unlock);
        }
    }

    // The session popup (#341): modal, once per break. "Save the log first" opens the usual Save log before clearing it.
    // V1 and V2, and light, dark or auto, swap live with no restart: the window fades out, the change is made, and it fades
    // back in. Reduce Motion: the change is immediate.
    private void ShowDesign(bool design, bool fade) => FadeThrough(() =>
    {
        DesignRoot.IsVisible = design;
        WindowContent.IsVisible = !design;
        UseTitleRow(design && OperatingSystem.IsWindows());
        ThemeDialogs(design);
        // A dialog open over the switch (Settings): the picture behind it belongs to the design that is now shown.
        HideBackdrop();
        ShowBackdrop(IsBlocked);
    }, fade);

    private Menu? titleMenu;

    // The new design's File and Help move into the title bar, and the system's own title bar gives way to it. Only Windows:
    // macOS has them in the system menu bar, and Linux title bars differ too much from one desktop to the next.
    internal void UseTitleRow(bool use)
    {
        if (use && titleMenu == null && DesignRoot.FindControl<Menu>("MenuBar") is { } menu)
        {
            ((Panel)menu.Parent!).Children.Remove(menu);
            TitleMenu.Children.Add(titleMenu = menu);
            // The dialog layer does not reach up here, so the menu is turned off under a modal dialog as the classic one is.
            menu.IsEnabled = !IsBlocked;
        }
        TitleRow.IsVisible = use;
        ExtendClientAreaTitleBarHeightHint = use ? TitleRow.Height : -1;
        ExtendClientAreaToDecorationsHint = use;
    }

    private Avalonia.Markup.Xaml.Styling.StyleInclude? dialogTheme;
    private Avalonia.Markup.Xaml.Styling.StyleInclude? dialogMotion;

    // The new design's look reaches every dialog, wizard and popup drawn on the dialog layer, not only the page (owner 2026-12-22).
    // The classic design keeps its own look: the file is on the layer only while the new design is on.
    internal void ThemeDialogs(bool design)
    {
        if (design && dialogTheme == null)
        {
            dialogTheme = new Avalonia.Markup.Xaml.Styling.StyleInclude(new Uri("avares://UsbHelper/")) { Source = new Uri("avares://UsbHelper/V2Theme.axaml") };
            DialogLayer.Styles.Add(dialogTheme);
            if (!MotionPolicy.Reduced)
            {
                DialogLayer.Styles.Add(dialogMotion = Motion());
            }
        }
        else if (!design && dialogTheme != null)
        {
            DialogLayer.Styles.Remove(dialogTheme);
            if (dialogMotion != null)
            {
                DialogLayer.Styles.Remove(dialogMotion);
                dialogMotion = null;
            }
            dialogTheme = null;
        }
    }

    internal bool DialogsAreThemed => dialogTheme != null;

    /// <summary>Makes <paramref name="change"/> between a fade out and a fade in.</summary>
    internal async void FadeThrough(Action change, bool fade = true) => await FadeThroughAsync(change, fade);

    internal async Task FadeThroughAsync(Action change, bool fade = true)
    {
        if (!fade || MotionPolicy.Reduced)
        {
            change();
            return;
        }
        DesignSwitch.Transitions = [new Avalonia.Animation.DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(140) * MotionPolicy.Slowdown }];
        DesignSwitch.Opacity = 0;
        await Task.Delay(TimeSpan.FromMilliseconds(160) * MotionPolicy.Slowdown);
        change();
        DesignSwitch.Opacity = 1;
    }

    private async void ShowSessionOffer(MainViewModel viewModel, SessionOffer offer)
    {
        var choice = await new SessionWindow(offer).ShowDialog<SessionChoice?>(this);
        if (viewModel.SessionOffer != offer)
        {
            return;
        }
        switch (choice)
        {
            case SessionChoice.SaveThenNewSession:
                // The log is cleared only once it is saved: a cancelled or failed save keeps the session.
                var (message, saved) = await LogWindow.TrySaveLog(this, viewModel.Log);
                ExportResult.Text = saved ? message : message ?? Strings.SessionNotSaved;
                if (saved)
                {
                    viewModel.StartNewSession();
                }
                else
                {
                    viewModel.KeepSession();
                }
                break;
            case SessionChoice.NewSession:
                viewModel.StartNewSession();
                break;
            case SessionChoice.Restart when await ConfirmExitTests():
                viewModel.Restart();
                break;
            default:
                viewModel.KeepSession();
                break;
        }
    }

    // Open file (owner 2026-12-22): a report JSON from the picker or dropped on the window is shown instead of the connected devices.
    async void IMainWindowActions.OpenFile()
    {
        if (IsBlocked)
        {
            return;
        }
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Strings.OpenFileTitle,
            FileTypeFilter = [new FilePickerFileType("JSON") { Patterns = ["*.json"] }],
        });
        if (files.Count > 0)
        {
            await ViewFile(files[0]);
        }
    }

    private async Task ViewFile(IStorageFile file)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }
        string json;
        try
        {
            await using var stream = await file.OpenReadAsync();
            using var reader = new StreamReader(stream);
            json = await reader.ReadToEndAsync();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            viewModel.Notice = string.Format(CultureInfo.CurrentCulture, Strings.ViewFileFailed, file.Name, e.Message);
            return;
        }
        // The tree fades out, the file's tree fades in; the banner grows in. A file that cannot be read changes nothing.
        string? error = null;
        await FadeThroughAsync(() => error = viewModel.OpenFile(file.Name, json));
        viewModel.Notice = error;
    }

    void IMainWindowActions.CloseFile()
    {
        if (DataContext is MainViewModel viewModel)
        {
            FadeThrough(viewModel.CloseFile, fade: true);
        }
    }

    // The banner grows and fades with the file, and back; Reduce Motion: it just appears.
    private void ShowViewBanner(bool open)
    {
        if (MotionPolicy.Reduced)
        {
            ViewBanner.IsVisible = open;
            ViewBanner.MaxHeight = open ? 80 : 0;
            ViewBanner.Opacity = open ? 1 : 0;
            return;
        }
        ViewBanner.Transitions ??=
        [
            new Avalonia.Animation.DoubleTransition { Property = MaxHeightProperty, Duration = TimeSpan.FromMilliseconds(220) },
            new Avalonia.Animation.DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(220) },
        ];
        if (open)
        {
            ViewBanner.IsVisible = true;
        }
        ViewBanner.MaxHeight = open ? 80 : 0;
        ViewBanner.Opacity = open ? 1 : 0;
        if (!open)
        {
            DispatcherTimer.RunOnce(() => ViewBanner.IsVisible = ViewBanner.MaxHeight > 0, TimeSpan.FromMilliseconds(240));
        }
    }

    // A JSON file dropped anywhere on the window opens as Open file does.
    private static IStorageFile? DroppedJson(DragEventArgs e) =>
        e.DataTransfer.TryGetFiles()?.OfType<IStorageFile>().FirstOrDefault(file => file.Name.EndsWith(".json", StringComparison.OrdinalIgnoreCase));

    async void IMainWindowActions.ConfirmRefresh()
    {
        if (IsBlocked)
        {
            return;
        }
        if (DataContext is MainViewModel viewModel && await new RefreshWindow().ShowDialog<bool?>(this) is { } clearLog)
        {
            Frames.Clear();
            viewModel.RequestRefresh(clearLog);
        }
    }

    async void IMainWindowActions.ShowCustomGuide(CustomGuideViewModel editor)
    {
        await new CustomGuideWindow { DataContext = editor }.ShowDialog(this);
        (DataContext as MainViewModel)?.CustomGuideClosed();
    }

    async void IMainWindowActions.ShowPhilosophyWizard(PhilosophyWizardViewModel wizard)
    {
        var window = new PhilosophyWizardWindow { DataContext = wizard };
        await window.ShowDialog(this);
        (DataContext as MainViewModel)?.PhilosophyWizardClosed(wizard, window.KeepDraft);
    }

    void IMainWindowActions.ShowAbout() =>
        _ = new AboutWindow { DataContext = new AboutViewModel { Database = (DataContext as MainViewModel)?.DatabaseVersion, DatabaseDetail = (DataContext as MainViewModel)?.DatabaseMarkerDetail } }.ShowDialog(this);

    void IMainWindowActions.Exit() => _ = ExitAsked();

    // Takes the screenshot first, so it shows the window as it was when the user chose Export. Then the export popup asks for
    // the name and the parts. Async void, run by the command: any failure is shown instead of ending the app.
    async void IMainWindowActions.ExportSetup()
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }
        try
        {
            var screenshot = Screenshot();
            var options = new ExportOptions(viewModel);
            var action = await new ExportWindow { DataContext = options }.ShowDialog<ExportAction?>(this);
            options.Close();
            if (action == null)
            {
                return;
            }
            await RunExport(viewModel, options, action.Value, screenshot);
        }
        catch (Exception ex)
        {
            ExportResult.Text = string.Format(CultureInfo.CurrentCulture, Strings.ExportSetupFailed, ex.Message);
        }
    }

    // The export in memory: the file is opened only when it is finished.
    private static byte[] MakeExport(MainViewModel viewModel, ExportParts parts, byte[] screenshot, DateTime now, string? diagnostics = null)
    {
        using var buffer = new MemoryStream();
        viewModel.WriteStandards ??= Report.StandardsPdf.Make;
        viewModel.Export(buffer, parts, screenshot, now, diagnostics: diagnostics);
        return buffer.ToArray();
    }

    // The raw system data for the full JSON (owner 2026-12-22): read in the background with a bar that glides, as it can take a minute.
    // Null when it cannot be read; the JSON is then made without it.
    private async Task<string?> ReadDiagnostics()
    {
        // A file is open: its own raw data goes into the JSON (the view model has it), never this computer's.
        if ((DataContext as MainViewModel)?.IsViewing == true)
        {
            return null;
        }
        var dialog = new ProgressWindow(Strings.ExportSetupTitle, Strings.ExportReadingComputer);
        _ = dialog.ShowDialog(this);
        try
        {
            var progress = new Progress<double>(dialog.Set);
            return await Task.Run(() => Platform.DiagnosticsDump.Read(progress));
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or IOException)
        {
            return null;
        }
        finally
        {
            dialog.Close();
        }
    }

    // Smaller screens: a window that does not fit the screen's working area, title bar included, opens maximized.
    private void FitToScreen()
    {
        if (Screens.ScreenFromWindow(this) is not { } screen)
        {
            return;
        }
        var frame = FrameSize ?? ClientSize;
        if (frame.Width * screen.Scaling > screen.WorkingArea.Width || frame.Height * screen.Scaling > screen.WorkingArea.Height)
        {
            WindowState = WindowState.Maximized;
        }
    }

    /// <summary>Makes the export the user chose and saves or opens it; shown in the export result line. For the Export popup and the new design's Export tab.</summary>
    internal async Task RunExport(MainViewModel viewModel, ExportOptions options, ExportAction action, byte[] screenshot)
    {
        try
        {
            var now = DateTime.Now;
            var name = viewModel.SaveFileName(options.Parts, now);
            if (action == ExportAction.Open)
            {
                // One part, opened at once in its app: written to a folder of the app's own under the temporary folder.
                var folder = Path.Combine(Path.GetTempPath(), "USB-Helper export");
                Directory.CreateDirectory(folder);
                var path = Path.Combine(folder, name);
                var diagnosticsForOpen = options.Parts.HasFlag(ExportParts.Setup) ? await ReadDiagnostics() : null;
                ExportResult.Text = Strings.ExportSetupWorking;
                var made = MakeExport(viewModel, options.Parts, screenshot, now, diagnosticsForOpen);
                await File.WriteAllBytesAsync(path, made);
                ExportResult.Text = await Launcher.LaunchFileInfoAsync(new FileInfo(path))
                    ? string.Format(CultureInfo.CurrentCulture, Strings.ExportSetupOpened, name)
                    : string.Format(CultureInfo.CurrentCulture, Strings.ExportSetupOpenFailed, path);
                return;
            }
            var extension = Path.GetExtension(name)[1..];
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = Strings.ExportSetupTitle,
                SuggestedFileName = name,
                DefaultExtension = extension,
                FileTypeChoices = [new FilePickerFileType(extension.ToUpperInvariant()) { Patterns = [$"*.{extension}"] }],
            });
            if (file == null)
            {
                return;
            }
            var diagnostics = options.Parts.HasFlag(ExportParts.Setup) ? await ReadDiagnostics() : null;
            ExportResult.Text = Strings.ExportSetupWorking;
            var bytes = MakeExport(viewModel, options.Parts, screenshot, now, diagnostics);
            // Only now is the file opened and written, in one go: nothing holds it while the export is made.
            await using (var stream = await file.OpenWriteAsync())
            {
                await stream.WriteAsync(bytes);
            }
            ExportResult.Text = string.Format(CultureInfo.CurrentCulture, Strings.ExportSetupSaved, file.Name);

        }
        catch (Exception ex)
        {
            ExportResult.Text = string.Format(CultureInfo.CurrentCulture, Strings.ExportSetupFailed, ex.Message);
        }
    }

    /// <summary>The export result line's text, for the new design, which shows it in its Export tab.</summary>
    internal string? ExportResultText => ExportResult.Text;

    /// <summary>The window as drawn now, as PNG, for an export.</summary>
    internal byte[] TakeScreenshot(double? scale = null, Size? layoutSize = null) => Screenshot(scale, layoutSize);

    // The window's content as drawn, at the screen's scale, as PNG; an open log or PDF is not part of it, as it was not when
    // those were windows of their own (#637).
    // With a layout size, the content is laid out at that size for the picture, whatever size the window has: a runner's small
    // screen then does not change the picture. The window itself is not resized; its layout is made again afterwards.
    private byte[] Screenshot(double? renderScale = null, Size? layoutSize = null, bool withDialogs = false)
    {
        var scale = renderScale ?? RenderScaling;
        var logical = layoutSize ?? Bounds.Size;
        var size = new PixelSize((int)Math.Ceiling(logical.Width * scale), (int)Math.Ceiling(logical.Height * scale));
        var root = Content as Control;
        var laidOut = layoutSize is not null && root is not null;
        var before = root?.Bounds ?? default;
        if (laidOut)
        {
            root!.Measure(logical);
            root.Arrange(new Rect(logical));
        }
        // A laid-out picture is drawn at scale 1 with the content scaled up: a bitmap at another scale draws every shadow far too large
        // (Shadows), so the shadows had to be left out; with the transform they stay, as in the window.
        var scaleUp = laidOut && scale != 1;
        var dpi = scaleUp ? 96 : 96 * scale;
        using var bitmap = new RenderTargetBitmap(size, new Vector(dpi, dpi));
        // Hiding the layer takes the focus from a dialog in it; it gets it back after.
        var focused = FocusManager?.GetFocusedElement();
        DialogLayer.IsVisible = withDialogs;
        var backdrop = BackdropLayer.IsVisible;
        BackdropLayer.IsVisible = withDialogs && backdrop;
        // The shadows are left out of a screenshot taken at another scale (Shadows).
        var shadows = scale == 1 || scaleUp ? null : Shadows.LeaveOut(this);
        Panel? inner = null, outer = null;
        try
        {
            if (laidOut)
            {
                // The window's own background first: the content alone is drawn without it.
                using (var context = bitmap.CreateDrawingContext(true))
                {
                    context.DrawRectangle(Background ?? Avalonia.Media.Brushes.Transparent, null, new Rect(new Size(size.Width, size.Height)));
                }
                if (scaleUp)
                {
                    // Only a visual inside the drawn one has its transform applied: the content goes in a panel that scales it.
                    inner = new Panel { RenderTransformOrigin = RelativePoint.TopLeft, RenderTransform = new Avalonia.Media.ScaleTransform(scale, scale) };
                    outer = new Panel();
                    Content = null;
                    inner.Children.Add(root!);
                    outer.Children.Add(inner);
                    Content = outer;
                    outer.Measure(new Size(size.Width, size.Height));
                    outer.Arrange(new Rect(0, 0, size.Width, size.Height));
                    inner.Arrange(new Rect(logical));
                    bitmap.Render(outer);
                }
                else
                {
                    bitmap.Render(root!);
                }
            }
            else
            {
                bitmap.Render(this);
            }
        }
        finally
        {
            if (outer is not null)
            {
                inner!.Children.Clear();
                outer.Children.Clear();
                Content = root;
            }
            if (laidOut)
            {
                // Back to the layout the window gave it, at once: the window's own pass may not come before the next look.
                root!.Measure(before.Size);
                root.Arrange(before);
                InvalidateMeasure();
            }
            shadows?.Dispose();
            DialogLayer.IsVisible = true;
            BackdropLayer.IsVisible = backdrop;
            if (focused is Visual visual && DialogLayer.IsVisualAncestorOf(visual))
            {
                focused.Focus();
            }
        }
        using var png = new MemoryStream();
        bitmap.Save(png, new PngBitmapEncoderOptions());
        return png.ToArray();
    }

    // Every CI screenshot is 2560x1440: the content laid out at 1280x720 and drawn at twice the scale, on every system, whatever the
    // size of the runner's small screen (and so the same size for a GIF of light and dark).
    private static readonly Size ScreenshotLayout = new(1280, 720);
    private const double ScreenshotScale = 2;

    // #709: the README screenshots. At the window's default size, once the tree and displays are read (at most a minute),
    // with a few seconds for the layout to settle; then the app quits, with exit code 1 when the file could not be saved.
    internal void SaveScreenshotWhenLoaded(string file, Action<int> quit, IReadOnlyList<string>? tabs = null, bool example = false)
    {
        // The runner's mouse pointer, wherever it happens to rest, would highlight a row in one run and not in the next.
        IsHitTestVisible = false;
        Opened += async (_, _) =>
        {
            WindowState = WindowState.Normal;
            // The picture is laid out at its own size (Screenshot), so the window's size does not matter; this is only for the live view.
            Width = 1280;
            Height = 720;
            var started = DateTime.UtcNow;
            while (DataContext is MainViewModel { IsLoading: true } && DateTime.UtcNow - started < TimeSpan.FromMinutes(1))
            {
                await Task.Delay(500);
            }
            await Task.Delay(TimeSpan.FromSeconds(3));
            if (example && DataContext is MainViewModel exampleModel)
            {
                // The setup of the README pictures, in place of the CI machine's own few devices: the MacBook on a Mac, the ASUS on
                // Windows and Linux. It is shown as that computer, not as an opened file, so the picture looks like the real app.
                using var example = typeof(MainWindow).Assembly.GetManifestResourceStream(OperatingSystem.IsMacOS() ? "example-mac.json" : "example-asus.json")!;
                using var reader = new StreamReader(example);
                exampleModel.ShowExample(await reader.ReadToEndAsync());
                if (exampleModel.HasDisconnected)
                {
                    // The CI check: a picture that says "missing" would show the runner's own devices, not the example.
                    throw new IOException("The example picture shows missing devices.");
                }
                await Task.Delay(TimeSpan.FromSeconds(2));
            }
            try
            {
                if (tabs is { Count: > 0 } && this.GetVisualDescendants().OfType<DesignShell>().FirstOrDefault() is { } shell)
                {
                    // The new design: one screenshot per tab, after a moment for the tab to draw.
                    foreach (var view in tabs)
                    {
                        await ScreenshotView(shell, view.ToLowerInvariant(), Path.ChangeExtension(file, null) + "-" + view.ToLowerInvariant());
                    }
                }
                else
                {
                    await File.WriteAllBytesAsync(file, Screenshot(ScreenshotScale, ScreenshotLayout));
                }
                quit(0);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine($"The screenshot could not be saved: {e.Message}");
                quit(1);
            }
        };
    }

    // One view of the pull request pictures: a tab, the open status panel, a popup, or the panel in motion. A view that
    // shows something hidden opens it, takes the picture and closes it again.
    private async Task ScreenshotView(DesignShell shell, string view, string name)
    {
        if (view.EndsWith("motion", StringComparison.Ordinal))
        {
            await RecordMotion(shell, view, name);
            return;
        }
        InAppDialog? dialog = view switch
        {
            "welcome" => new WelcomeWindow((DataContext as MainViewModel)?.StartingPoint),
            "report" => new ReportWindow { DataContext = new ReportOptions(ReportKind.Bug, "") },
            "refresh" => new RefreshWindow(),
            "close" => new CloseChoiceWindow(),
            _ => null,
        };
        if (dialog != null || view == "status")
        {
            shell.ShowTab("Setup");
        }
        else if (!shell.ShowTab(view))
        {
            throw new IOException($"--tab {view}: there is no such view.");
        }
        if (view == "status")
        {
            shell.SetRail(true);
        }
        _ = dialog?.ShowDialog(this);
        await Task.Delay(TimeSpan.FromSeconds(2));
        await File.WriteAllBytesAsync(name + ".png", Screenshot(ScreenshotScale, ScreenshotLayout, withDialogs: dialog != null));
        dialog?.Close();
        if (view == "status")
        {
            shell.SetRail(false);
            // A slow runner had not finished closing it after one second: the next popup blurred it half open.
            await Task.Delay(TimeSpan.FromSeconds(2));
        }
    }

    // The motions the pull request pictures record: what is shown, what happens at which time (milliseconds at the real
    // speed) and how long it takes.
    private async Task RecordMotion(DesignShell shell, string view, string name)
    {
        var tab = view == "scrollmotion" ? "Settings" : "Setup";
        shell.ShowTab(tab);
        await Task.Delay(TimeSpan.FromSeconds(1));
        switch (view)
        {
            case "pagemotion":
                // Down the sidebar and back to Setup, to show the pages and the header row moving.
                shell.Refold();
                await Record(name, 3600, (200, () => shell.ShowTab("Log")), (900, () => shell.ShowTab("USB standards")),
                    (1600, () => shell.ShowTab("Settings")), (2300, () => shell.ShowTab("Log")), (2900, () => shell.ShowTab("Setup")));
                break;
            case "demomotion":
                await RecordDemo(shell, name);
                break;
            case "statusmotion":
                await Record(name, 2000, (200, () => shell.SetRail(true)), (1100, () => shell.SetRail(false)));
                break;
            case "popupmotion":
                var dialog = new WelcomeWindow();
                await Record(name, 1400, (200, () => _ = dialog.ShowDialog(this)), (1100, () => dialog.Close()));
                break;
            case "thememotion" when Application.Current is { } app:
                var theme = app.RequestedThemeVariant;
                var other = theme == ThemeVariant.Dark ? ThemeVariant.Light : ThemeVariant.Dark;
                await Record(name, 2000, (200, () => FadeThrough(() => app.RequestedThemeVariant = other)),
                    (1100, () => FadeThrough(() => app.RequestedThemeVariant = theme)));
                break;
            case "scrollmotion":
                // The page that scrolls furthest on the tab: down in small steps, then the bar is left to fade out.
                var page = this.GetVisualDescendants().OfType<ScrollViewer>().Where(s => s.IsEffectivelyVisible)
                    .MaxBy(s => s.Extent.Height - s.Viewport.Height)
                    ?? throw new IOException("--tab scrollmotion: nothing scrolls.");
                var steps = Enumerable.Range(1, 12)
                    .Select(i => (200 + (i * 40), (Action)(() => page.Offset = page.Offset.WithY(i * 25)))).ToArray();
                // Back to the top first: the unrecorded run before the recording leaves the page scrolled down.
                await Record(name, 2400, [(0, () => page.Offset = default), .. steps]);
                page.Offset = default;
                break;
            default:
                throw new IOException($"--tab {view}: there is no such motion.");
        }
    }

    // Frames named after their time at the real speed in milliseconds (release/screenshots-compare.py makes the
    // animation). Drawn at 1280x720, held at that size so the window's own layout passes during the motion do not change it.
    // A runner draws too few frames at the real speed, so every motion is slowed while it is recorded. Once before,
    // unrecorded: the first time lays out and shapes what appears, which would stall the recording.
    private Task Record(string name, long length, params (int At, Action Do)[] events) => Record(name, length, long.MaxValue, null, events);

    // settle: once that long has passed since an event, the clock jumps to the next one. overlay: drawn on top of each frame.
    private async Task Record(string name, long length, long settle, Action<RenderTargetBitmap>? overlay, (int At, Action Do)[] events)
    {
        if (Content is not Control root)
        {
            return;
        }
        const int slow = 8;
        var (width, height, horizontal, vertical) = (root.Width, root.Height, root.HorizontalAlignment, root.VerticalAlignment);
        (root.Width, root.Height) = (ScreenshotLayout.Width, ScreenshotLayout.Height);
        (root.HorizontalAlignment, root.VerticalAlignment) = (Avalonia.Layout.HorizontalAlignment.Left, Avalonia.Layout.VerticalAlignment.Top);
        var frames = new List<(long At, RenderTargetBitmap Picture)>();
        MotionPolicy.Slowdown = slow;
        SlowStyles(slow);
        try
        {
            foreach (var (_, action) in events)
            {
                action();
                await Task.Delay(TimeSpan.FromMilliseconds(100 * slow));
            }
            await Task.Delay(TimeSpan.FromMilliseconds(600 * slow));
            var clock = System.Diagnostics.Stopwatch.StartNew();
            long skipped = 0, last = 0;
            long At() => (clock.ElapsedMilliseconds / slow) + skipped;
            var next = 0;
            while (At() < length)
            {
                if (At() - last > settle)
                {
                    skipped += Math.Max(0, (next < events.Length ? events[next].At : length) - At());
                }
                var due = At() + 33; // 30 frames a second at the real speed
                var fired = false;
                while (next < events.Length && At() >= events[next].At)
                {
                    events[next++].Do();
                    last = At();
                    fired = true;
                }
                if (fired)
                {
                    // What was started takes its first step on the next tick: drawn now, a new page would flash by whole.
                    await Task.Delay(50);
                }
                var picture = new RenderTargetBitmap(new PixelSize((int)ScreenshotLayout.Width, (int)ScreenshotLayout.Height));
                using (var context = picture.CreateDrawingContext(true))
                {
                    context.DrawRectangle(Background ?? Avalonia.Media.Brushes.Transparent, null, new Rect(ScreenshotLayout));
                }
                var at = At();
                picture.Render(root);
                overlay?.Invoke(picture);
                frames.Add((at, picture));
                await Task.Delay(TimeSpan.FromMilliseconds(Math.Max(1, (due - At()) * slow)));
            }
            foreach (var (at, picture) in frames)
            {
                using var stream = File.Create(string.Create(CultureInfo.InvariantCulture, $"{name}-{at:0000}.png"));
                picture.Save(stream, new PngBitmapEncoderOptions());
            }
        }
        finally
        {
            MotionPolicy.Slowdown = 1;
            SlowStyles(1.0 / slow);
            frames.ForEach(frame => frame.Picture.Dispose());
            (root.Width, root.Height, root.HorizontalAlignment, root.VerticalAlignment) = (width, height, horizontal, vertical);
        }
    }

    // The durations in V2Motion.axaml, on the window, the page and the dialog layer.
    private void SlowStyles(double factor)
    {
        var done = new HashSet<object>(ReferenceEqualityComparer.Instance);
        foreach (var include in new Control[] { this, DesignRoot, DialogLayer }
            .SelectMany(owner => owner.Styles).OfType<Avalonia.Markup.Xaml.Styling.StyleInclude>()
            .Where(include => include.Source?.OriginalString.EndsWith("V2Motion.axaml", StringComparison.Ordinal) == true))
        {
            foreach (var style in ((Styles)include.Loaded).OfType<Style>())
            {
                foreach (var animation in style.Animations.OfType<Avalonia.Animation.Animation>().Where(done.Add))
                {
                    animation.Duration *= factor;
                }
                foreach (var transition in style.Setters.OfType<Setter>().Select(setter => setter.Value).OfType<Avalonia.Animation.Transitions>()
                    .SelectMany(transitions => transitions).OfType<Avalonia.Animation.TransitionBase>().Where(done.Add))
                {
                    transition.Duration *= factor;
                }
            }
        }
    }

    // Fire and forget: a clipboard Windows cannot open leaves the old content, nothing else breaks.
    void IMainWindowActions.CopyText(string text) => _ = Clipboard?.SetTextAsync(text);

    void IMainWindowActions.OpenLink(Uri url) => _ = Launcher.LaunchUriAsync(url);

    // The report popup (type, title, notes). Then the report file is
    // saved where the user chooses and the GitHub form opens; the user attaches the zip by hand. Nothing is sent by the app.
    void IMainWindowActions.ShowReport(ReportKind kind) => _ = ShowReport(kind, "", null);

    // What is asked once the window shows, one popup after the other.
    private async Task OfferAtStart()
    {
        await OfferCrashReport();
        if (DataContext is MainViewModel { WelcomeAtStart: true })
        {
            await ShowWelcome();
        }
    }

    /// <summary>The welcome popup, at the first start and from Settings.</summary>
    internal async Task ShowWelcome()
    {
        if (DataContext is MainViewModel viewModel)
        {
            var choice = await new WelcomeWindow(viewModel.WelcomeAtStart ? null : viewModel.StartingPoint).ShowDialog<string?>(this);
            viewModel.ChooseUsage(choice);
            // A card was clicked, not just closed: back to Setup, where the choice shows, and the status panel bounces
            // again (owner 2026-12-26). After the popup has faded, so the bounce is seen.
            if (choice != null && this.GetVisualDescendants().OfType<DesignShell>().FirstOrDefault() is { } shell)
            {
                shell.ShowTab("Setup");
                DispatcherTimer.RunOnce(shell.Peek, TimeSpan.FromMilliseconds(400));
            }
        }
    }

    // After a run that ended abnormally (the log on disk): asks once; Report opens the report popup as a bug with that log.
    private async Task OfferCrashReport()
    {
        if (CrashLog.Current is not { } crash || DataContext is not MainViewModel viewModel || crash.PendingText() is not { } text)
        {
            return;
        }
        var choice = await new CrashPromptWindow().ShowDialog<string>(this);
        if (choice == "report")
        {
            if (await ShowReport(ReportKind.Bug, Strings.CrashReportTitle, text))
            {
                crash.Dismiss();
            }
            return;
        }
        crash.Dismiss();
    }

    // Returns whether the report was saved.
    private async Task<bool> ShowReport(ReportKind kind, string title, string? crashLog)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return false;
        }
        try
        {
            var options = new ReportOptions(kind, title);
            if (!await new ReportWindow { DataContext = options }.ShowDialog<bool>(this))
            {
                return false;
            }
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = Strings.ReportSaveTitle,
                SuggestedFileName = ReportOptions.FileName(DateTime.Now),
                DefaultExtension = "json",
                FileTypeChoices = [new FilePickerFileType("JSON") { Patterns = ["*.json"] }],
            });
            if (file == null)
            {
                return false;
            }
            var diagnostics = await ReadDiagnostics();
            using var buffer = new MemoryStream();
            viewModel.WriteReportJson(buffer, options.Kind, options.Title, options.Notes, DateTime.Now, crashLog, diagnostics);
            await using (var stream = await file.OpenWriteAsync())
            {
                await stream.WriteAsync(buffer.ToArray());
            }
            ((IMainWindowActions)this).OpenLink(viewModel.ReportLink(options.Kind, options.Title));
            ExportResult.Text = string.Format(CultureInfo.CurrentCulture, Strings.ReportSaved, file.Name);
            return true;
        }
        catch (Exception ex)
        {
            ExportResult.Text = string.Format(CultureInfo.CurrentCulture, Strings.ReportFailed, ex.Message);
            return false;
        }
    }

    // One Tests window at a time (#715): a second click brings the open one to the front.
    void IMainWindowActions.ShowTests()
    {
        if (testsWindow != null)
        {
            testsWindow.Activate();
            return;
        }
        if (DataContext is MainViewModel viewModel)
        {
            viewModel.Tests.RefreshDrives();
            testsWindow = new TestsWindow(viewModel.Tests);
            testsWindow.Closed += (_, _) => testsWindow = null;
            testsWindow.Show(this);
        }
    }

    // One log window at a time: a second click brings the open one to the front.
    void IMainWindowActions.ShowLog()
    {
        if (logWindow != null)
        {
            logWindow.Activate();
            return;
        }
        if (DataContext is MainViewModel viewModel)
        {
            logWindow = new LogWindow(viewModel.Log);
            logWindow.Closed += (_, _) => logWindow = null;
            logWindow.Show(this);
        }
    }






    // A source entry was clicked (#333).
    private async void OpenSource(object? sender, RoutedEventArgs e)
    {
        if ((sender as Control)?.DataContext is SourceEntry entry)
        {
            sourceOpener ??= new UsbHelper.Core.Database.SourceOpener(UsbHelper.Core.Database.SourceOpener.NextTo(SettingsFile.Default.Path), new System.Net.Http.HttpClient());
            await SourceRouter.OpenAsync(sourceOpener, this, entry);
        }
    }

    public async Task ShowPdfAsync(string path, string title, int? page, string? notice)
    {
        if (!PdfViewerWindow.TryOpen(this, path, title, page, notice))
        {
            await ShowMessageAsync(Strings.PdfViewerFailed);
            await Launcher.LaunchFileInfoAsync(new FileInfo(path));
        }
    }

    public async Task OpenBrowserAsync(Uri url, string? message)
    {
        if (message != null)
        {
            await ShowMessageAsync(message);
        }
        await Launcher.LaunchUriAsync(url);
    }

    public async Task<string?> PickPdfAsync(string message)
    {
        await ShowMessageAsync(message);
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Strings.SourceOpenLocal,
            FileTypeFilter = [new FilePickerFileType("PDF") { Patterns = ["*.pdf"] }],
        });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    public Task ShowMessageAsync(string message)
    {
        if (DataContext is MainViewModel viewModel)
        {
            viewModel.Notice = message;
        }
        return Task.CompletedTask;
    }
}
