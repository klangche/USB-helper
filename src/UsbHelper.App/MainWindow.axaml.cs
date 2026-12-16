using System.Globalization;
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

    /// <summary>Where in-app dialogs open (#634).</summary>
    internal Panel Dialogs => DialogLayer;
    private UpdateWindow? updateWindow;

    public MainWindow()
    {
        InitializeComponent();
        // Before the tree item, which would otherwise take Enter to expand or collapse.
        Tree.AddHandler(KeyDownEvent, OpenCableMarkByKey, RoutingStrategies.Tunnel);
        // #276: a device row's kind menu, by right-click and by Shift+F10 or the menu key, which raise ContextRequested on
        // the focused item; it bubbles here. Other rows get no menu.
        Tree.AddHandler(ContextRequestedEvent, OpenKindMenu, RoutingStrategies.Bubble);
        // Only controllers collapse (#142): a double-click, arrow key, Enter or subtree collapse closes no other row.
        Tree.AddHandler(TreeViewItem.CollapsedEvent, KeepOpen);
        // A monitor connected or removed (#133): Windows sends WM_DISPLAYCHANGE, which Avalonia passes on as this event.
        Screens.Changed += (_, _) => (DataContext as MainViewModel)?.DisplaysChanged();
        Closed += (_, _) => (BrandingLogo.Source as Bitmap)?.Dispose();
        // Open in-app dialogs close with the window, as owned windows did: the wizard keeps its draft (#637).
        Closing += (_, e) =>
        {
            if (!e.Cancel && !exitChecked && DataContext is MainViewModel { Update: { IsBusy: false } update })
            {
                // Search for updates on every way out, then close for real once the popup (if any) is answered.
                exitChecked = true;
                e.Cancel = true;
                _ = CheckThenCloseAsync(update);
                return;
            }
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
        // #714: every in-app dialog that opens or closes is a log line and a label on the aliveness strip, by its title.
        Action<InAppDialog, bool> dialogs = (dialog, opened) =>
        {
            if (DataContext is MainViewModel viewModel && dialog.Title is { Length: > 0 } title)
            {
                if (opened)
                {
                    viewModel.Opened(title);
                }
                else
                {
                    viewModel.Closed(title);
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
        Closed += (_, _) => sessionTimer.Stop();
        Activated += (_, _) => (DataContext as MainViewModel)?.SessionActivated();
        // The menu and the top bar buttons run the view model's commands, which call back here.
        DataContextChanged += (_, _) =>
        {
            if (DataContext is MainViewModel viewModel)
            {
                viewModel.Window = this;
                viewModel.Theme = ThemeOf(ActualThemeVariant);
                ShowBrandingLogo(viewModel);
                viewModel.PropertyChanged += (_, e) =>
                {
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

    // #369: an outcome issue selects its device in the tree.
    private void SelectOutcomeIssue(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control { DataContext: OutcomeIssue issue } && DataContext is MainViewModel viewModel)
        {
            // Opened first: selecting the device builds the results again, and they keep what is open (#406).
            issue.IsOpen = !issue.IsOpen;
            viewModel.SelectDevice(issue.SubjectId);
        }
    }

    // #276: the kind menu of the device row the request came from; built each time, so only device rows have one.
    private void OpenKindMenu(object? sender, ContextRequestedEventArgs e)
    {
        if (e.Source is not Control { DataContext: NodeViewModel { IsDevice: true } item } source || DataContext is not MainViewModel viewModel)
        {
            return;
        }
        MenuItem Choice(string header, UsbHelper.Core.Detection.UsbDeviceKind? kind, bool enabled = true)
        {
            var choice = new MenuItem { Header = header, IsEnabled = enabled };
            choice.Click += (_, _) => viewModel.SelectKind(item.Id, kind);
            return choice;
        }
        var menu = new ContextMenu
        {
            ItemsSource = new object[]
            {
                new MenuItem { Header = Strings.KindMenu, IsEnabled = false },
                Choice(Strings.KindMenuCamera, UsbHelper.Core.Detection.UsbDeviceKind.Camera),
                Choice(Strings.KindMenuAudio, UsbHelper.Core.Detection.UsbDeviceKind.Audio),
                Choice(Strings.KindMenuBoth, UsbHelper.Core.Detection.UsbDeviceKind.CameraAndAudio),
                Choice(Strings.KindMenuNeither, UsbHelper.Core.Detection.UsbDeviceKind.Neither),
                Choice(Strings.KindMenuRemove, null, item.KindByUser),
            },
        };
        menu.Open(source);
        e.Handled = true;
    }

    // #266: hovering a port box shows its connector and highlights the path to it; leaving clears the highlight.
    private void PortBoxEntered(object? sender, PointerEventArgs e)
    {
        if (sender is Control { DataContext: NodeViewModel item } && DataContext is MainViewModel viewModel)
        {
            viewModel.HoverPort(item);
        }
    }

    private void PortBoxExited(object? sender, PointerEventArgs e) => (DataContext as MainViewModel)?.HoverPort(null);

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
        // The window under a modal dialog (settings, the overview, the export) is blurred, besides the dim layer; one blur of a
        // still picture while the dialog is open, nothing otherwise.
        WindowContent.Effect = blocked ? new Avalonia.Media.BlurEffect { Radius = 6 } : null;
        // macOS shows the menu in the system menu bar, outside the window (#178).
        foreach (var item in NativeMenu.GetMenu(this)?.Items.OfType<NativeMenuItem>() ?? Enumerable.Empty<NativeMenuItem>())
        {
            item.IsEnabled = !blocked;
        }
    }

    /// <summary>True when closing must not search for updates first (screenshot runs).</summary>
    public bool SkipExitCheck { get => exitChecked; set => exitChecked = value; }

    private bool exitChecked;

    private async Task CheckThenCloseAsync(UpdateViewModel update)
    {
        if (await update.CheckAtExitAsync())
        {
            var answered = new TaskCompletionSource();
            void Watch(object? _, System.ComponentModel.PropertyChangedEventArgs a)
            {
                if (a.PropertyName == nameof(UpdateViewModel.IsOffered) && !update.IsOffered)
                {
                    answered.TrySetResult();
                }
            }
            update.PropertyChanged += Watch;
            await answered.Task;
            update.PropertyChanged -= Watch;
            if (update.IsBusy)
            {
                return; // an install runs and closes the app itself
            }
        }
        Close();
    }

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
            _ = new SettingsWindow { DataContext = viewModel.Settings, Unlock = viewModel.Unlock, TestPhilosophyFile = viewModel.TestPhilosophyFile, CompareSetupFile = viewModel.CompareSetupFile }.ShowDialog(this);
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
            case SessionChoice.Restart:
                viewModel.Restart();
                break;
            default:
                viewModel.KeepSession();
                break;
        }
    }

    async void IMainWindowActions.ConfirmRefresh()
    {
        if (IsBlocked)
        {
            return;
        }
        if (DataContext is MainViewModel viewModel && await new RefreshWindow().ShowDialog<bool?>(this) is { } clearLog)
        {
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

    void IMainWindowActions.Exit() => Close();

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
            var now = DateTime.Now;
            var name = viewModel.SaveFileName(options.Parts, now);
            if (action == ExportAction.Open)
            {
                // One part, opened at once in its app: written to a folder of the app's own under the temporary folder.
                var folder = Path.Combine(Path.GetTempPath(), "USB-Helper export");
                Directory.CreateDirectory(folder);
                var path = Path.Combine(folder, name);
                ExportResult.Text = Strings.ExportSetupWorking;
                var made = MakeExport(viewModel, options.Parts, screenshot, now);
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
            ExportResult.Text = Strings.ExportSetupWorking;
            var bytes = MakeExport(viewModel, options.Parts, screenshot, now);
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

    // The export in memory: the file is opened only when it is finished.
    private static byte[] MakeExport(MainViewModel viewModel, ExportParts parts, byte[] screenshot, DateTime now)
    {
        using var buffer = new MemoryStream();
        viewModel.Export(buffer, parts, screenshot, now);
        return buffer.ToArray();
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

    // The window's content as drawn, at the screen's scale, as PNG; an open log or PDF is not part of it, as it was not when
    // those were windows of their own (#637).
    private byte[] Screenshot()
    {
        var scale = RenderScaling;
        var size = new PixelSize((int)Math.Ceiling(Bounds.Width * scale), (int)Math.Ceiling(Bounds.Height * scale));
        using var bitmap = new RenderTargetBitmap(size, new Vector(96 * scale, 96 * scale));
        // Hiding the layer takes the focus from a dialog in it; it gets it back after.
        var focused = FocusManager?.GetFocusedElement();
        DialogLayer.IsVisible = false;
        try
        {
            bitmap.Render(this);
        }
        finally
        {
            DialogLayer.IsVisible = true;
            if (focused is Visual visual && DialogLayer.IsVisualAncestorOf(visual))
            {
                focused.Focus();
            }
        }
        using var png = new MemoryStream();
        bitmap.Save(png, new PngBitmapEncoderOptions());
        return png.ToArray();
    }

    // #709: the README screenshots. At the window's default size, once the tree and displays are read (at most a minute),
    // with a few seconds for the layout to settle; then the app quits, with exit code 1 when the file could not be saved.
    internal void SaveScreenshotWhenLoaded(string file, Action<int> quit)
    {
        Opened += async (_, _) =>
        {
            WindowState = WindowState.Normal;
            Width = 1100;
            Height = 700;
            var started = DateTime.UtcNow;
            while (DataContext is MainViewModel { IsLoading: true } && DateTime.UtcNow - started < TimeSpan.FromMinutes(1))
            {
                await Task.Delay(500);
            }
            await Task.Delay(TimeSpan.FromSeconds(3));
            try
            {
                await File.WriteAllBytesAsync(file, Screenshot());
                quit(0);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine($"The screenshot could not be saved: {e.Message}");
                quit(1);
            }
        };
    }

    // Fire and forget: a clipboard Windows cannot open leaves the old content, nothing else breaks.
    void IMainWindowActions.CopyText(string text) => _ = Clipboard?.SetTextAsync(text);

    void IMainWindowActions.OpenLink(Uri url) => _ = Launcher.LaunchUriAsync(url);

    // The report popup (type, title, notes). The screenshot is taken first, so it shows the window as it was. Then the zip is
    // saved where the user chooses and the GitHub form opens; the user attaches the zip by hand. Nothing is sent by the app.
    async void IMainWindowActions.ShowReport(ReportKind kind)
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }
        try
        {
            var screenshot = Screenshot();
            var options = new ReportOptions(kind);
            if (!await new ReportWindow { DataContext = options }.ShowDialog<bool>(this))
            {
                return;
            }
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = Strings.ReportSaveTitle,
                SuggestedFileName = ReportOptions.FileName(DateTime.Now),
                DefaultExtension = "zip",
                FileTypeChoices = [new FilePickerFileType("ZIP") { Patterns = ["*.zip"] }],
            });
            if (file == null)
            {
                return;
            }
            using var buffer = new MemoryStream();
            viewModel.WriteReportZip(buffer, options.Kind, options.Title, options.Notes, screenshot, DateTime.Now);
            await using (var stream = await file.OpenWriteAsync())
            {
                await stream.WriteAsync(buffer.ToArray());
            }
            ((IMainWindowActions)this).OpenLink(viewModel.ReportLink(options.Kind, options.Title));
            ExportResult.Text = string.Format(CultureInfo.CurrentCulture, Strings.ReportSaved, file.Name);
        }
        catch (Exception ex)
        {
            ExportResult.Text = string.Format(CultureInfo.CurrentCulture, Strings.ReportFailed, ex.Message);
        }
    }

    void IMainWindowActions.ShowOverview()
    {
        if (DataContext is MainViewModel viewModel && viewModel.Roots.Count > 0)
        {
            // #695: it opens in the layout the settings pick for the PDF and export; the buttons there change only the window.
            var window = new OverviewWindow();
            window.View.Show(viewModel.Overview(), viewModel.Settings.OverviewLayout);
            _ = window.ShowDialog(this);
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

    private static void KeepOpen(object? sender, RoutedEventArgs e)
    {
        if (e.Source is TreeViewItem { DataContext: NodeViewModel node } item && !node.CanExpand)
        {
            item.SetCurrentValue(TreeViewItem.IsExpandedProperty, true);
        }
    }

    // The context menu key (or a right-click) on a tree item opens the mark of its line, the same as clicking its "+".
    private void OpenCableMark(object? sender, ContextRequestedEventArgs e) => e.Handled = ShowCableMark(e.Source);

    // Enter on the selected tree item does the same when its line can be marked: the "+" buttons are not in the Tab
    // order of the tree. Items without a markable line keep Enter for expanding and collapsing.
    private void OpenCableMarkByKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None)
        {
            e.Handled = ShowCableMark(e.Source);
        }
    }

    // A click on a line's mark badge opens the same menu as its "+".
    // Left button only: a right-click opens it through ContextRequested, once.
    private void OpenCableMarkByBadge(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(null).Properties.IsLeftButtonPressed)
        {
            e.Handled = ShowCableMark(e.Source);
        }
    }

    private static bool ShowCableMark(object? source)
    {
        var item = (source as Visual)?.FindAncestorOfType<TreeViewItem>(includeSelf: true);
        if (item?.DataContext is NodeViewModel { CanMark: true } node
            && item.GetVisualDescendants().OfType<Button>().FirstOrDefault(button => button.Name == "CableMark" && button.DataContext == node) is { } plus)
        {
            plus.Flyout?.ShowAt(plus);
            return true;
        }
        return false;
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
