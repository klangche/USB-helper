using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using UsbHelper.App.Licensing;
using UsbHelper.App.Platform;
using UsbHelper.App.Resources;
using UsbHelper.App.Settings;
using UsbHelper.App.Standards;
using UsbHelper.App.Themes;
using UsbHelper.App.Update;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.Database;
using UsbHelper.Core.Detection;
using UsbHelper.Core.Diagnostics;

namespace UsbHelper.App;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            if (OperatingSystem.IsMacOS())
            {
                MacNativeMenu.SetAppMenu(this, async () =>
            {
                // Quit stops a running test, so it asks first.
                if (desktop.MainWindow is not MainWindow main || await main.ConfirmExitTests())
                {
                    desktop.TryShutdown();
                }
            });
            }
            var screenshot = ScreenshotRequest.Parse(desktop.Args ?? []);
            if (screenshot != null)
            {
                RequestedThemeVariant = screenshot.Theme;
                if (screenshot.Tabs?.Any(view => view.EndsWith("Motion", StringComparison.OrdinalIgnoreCase)) == true)
                {
                    MotionPolicy.KeepMotionForRecording(); // before any window reads it
                }
            }
            var viewModel = Start(desktop, welcome: screenshot == null);
            if (screenshot is { Design: true })
            {
                viewModel.Settings.ForceDesign();
            }
            FollowTheme(viewModel.Settings);
            if (screenshot == null)
            {
                FollowColorMode(viewModel.Settings);
                FollowAppIcon(viewModel.Settings);
            }
            var window = new MainWindow { DataContext = viewModel };
            desktop.MainWindow = window;
            ShowOnNextStart(window);
            // While closing, a new start waits and then runs, instead of being sent to this window.
            desktop.Exit += (_, _) => Program.Instance?.StopAnswering();
            // Windows does not ask for an app outside the Store, so the app asks (owner 2026-12-28).
            if (OperatingSystem.IsWindows() && !Update.UpdateKinds.IsPackaged())
            {
                AvTest.DeviceConsent.Ask = device => Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(async () =>
                {
                    var camera = device == AvTest.DeviceConsent.Camera;
                    if (camera ? viewModel.Settings.CameraAllowed : viewModel.Settings.MicrophoneAllowed)
                    {
                        return true;
                    }
                    if (!await DeviceConsentDialog.Ask(window, camera))
                    {
                        return false;
                    }
                    if (camera)
                    {
                        viewModel.Settings.CameraAllowed = true;
                    }
                    else
                    {
                        viewModel.Settings.MicrophoneAllowed = true;
                    }
                    return true;
                });
            }
            if (screenshot != null)
            {
                // #709: no update check, so no popup covers the window.
                window.SaveScreenshotWhenLoaded(screenshot.File, desktop.Shutdown, screenshot.Tabs, screenshot.Example);
            }
            else if (viewModel.Update is { } update) // not on unsupported systems or in the Store app (#721)
            {
                // After the window shows, so the check never delays the start (#123).
                desktop.MainWindow.Opened += (_, _) => _ = update.CheckAtStartAsync();
            }
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static void ShowOnNextStart(MainWindow window) =>
        Program.Instance?.OnShow(() => Dispatcher.UIThread.Post(window.BringUp));

    // Light, dark or the system's own (the default), live when the choice changes.
    internal void FollowColorMode(SettingsViewModel settings)
    {
        void Apply() => RequestedThemeVariant = settings.ColorMode switch
        {
            "Light" => Avalonia.Styling.ThemeVariant.Light,
            "Dark" => Avalonia.Styling.ThemeVariant.Dark,
            _ => Avalonia.Styling.ThemeVariant.Default,
        };
        settings.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SettingsViewModel.ColorMode))
            {
                // The main window fades through the change; with none open yet it is applied at once.
                if ((ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow is MainWindow window)
                {
                    Dispatcher.UIThread.Post(() => window.FadeThrough(Apply));
                }
                else
                {
                    Dispatcher.UIThread.Post(Apply);
                }
            }
        };
        Apply();
    }

    // #756: the chosen theme is one Styles file after DefaultTheme.axaml; it is swapped live when the choice or the licence changes.
    private void FollowTheme(SettingsViewModel settings)
    {
        Avalonia.Styling.IStyle? added = null;
        AppTheme? shown = null;
        void Apply()
        {
            var theme = settings.ActiveTheme;
            if (theme == shown)
            {
                return;
            }
            if (added != null)
            {
                Styles.Remove(added);
                added = null;
            }
            if (theme.Create != null)
            {
                added = theme.Create();
                Styles.Add(added);
            }
            shown = theme;
        }
        settings.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SettingsViewModel.ActiveTheme))
            {
                Dispatcher.UIThread.Post(Apply);
            }
        };
        Apply();
    }

    // Startup (#86): the window shows at once; the database, the USB tree and the displays are read after it, off the UI
    // thread, each with its stage in the window. Then the app follows changes. The only place that picks the operating
    // system's detection.
    private static MainViewModel Start(IClassicDesktopStyleApplicationLifetime desktop, bool welcome)
    {
        var log = new EventLog();
        // Every line also goes to the log on disk, so a crash leaves it behind.
        if (CrashLog.Current is { } onDisk)
        {
            log.Added += onDisk.Append;
        }
        log.SessionStarted(AppVersion.Current);
        var settings = SettingsViewModel.Load(SettingsFile.Default, log);
        var cache = new DatabaseCache(DatabaseCache.NextTo(SettingsFile.Default.Path));
        StandardsContent.Current = StandardsUpdate.LoadAtStart(StandardsUpdate.NextTo(SettingsFile.Default.Path), EmbeddedDatabase.Version());
        var platform = PlatformServices.Current();
        if (!platform.IsSupported)
        {
            var unavailable = new MainViewModel(platform.ReadIdentity(), log: log, settings: settings);
            unavailable.Tests.Ticker = Tick; // #715: the Tests window's clock runs here too; Speed says it has no counters
            unavailable.Tests.DetectionAvailable = false; // and Reconnects says it cannot watch
            _ = LoadUnavailable(unavailable, log, platform, cache);
            return unavailable;
        }

        // Installed by the .msi (#124) or unzipped (#123): the update takes the matching release asset.
        // The app runs from the app folder below USB-helper.exe (#130).
        // The Store's MSIX (#721): the Store updates the app, so it gets no update check, menu item or update settings.
        var kind = OperatingSystem.IsMacOS() ? UpdateKind.MacOs : OperatingSystem.IsLinux() ? UpdateKind.Linux : UpdateKinds.For(UpdateKinds.TopFolder(AppContext.BaseDirectory), Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), UpdateKinds.IsPackaged());
        // macOS (#450): the app replaces itself from the next .dmg, unless its bundle's folder is not writable.
        var bundle = kind == UpdateKind.MacOs ? MacOsInstall.Bundle(AppContext.BaseDirectory) : null;
        var cannotInstall = kind switch
        {
            UpdateKind.MacOs => MacOsInstall.CannotReplace(bundle),
            // Linux (#1096): the AppImage file is replaced by the next one.
            UpdateKind.Linux => LinuxInstall.CannotReplace(LinuxInstall.AppImage),
            _ => null,
        };
        log.Add(kind switch
        {
            UpdateKind.Msi => "Installed by the .msi; updates use the .msi",
            UpdateKind.MacOs when cannotInstall == null => "macOS app; updates use the .dmg",
            UpdateKind.MacOs => $"macOS app; updates open the release page: {cannotInstall}",
            UpdateKind.Store => "Microsoft Store app; the Store updates it",
            UpdateKind.Linux when cannotInstall == null => "Linux AppImage; updates replace it",
            UpdateKind.Linux => $"Linux app; updates open the release page: {cannotInstall}",
            _ => "Portable; updates open the release page",
        });
        // A downloaded AppImage gets its own app menu entry and icon (#1321). A screenshot run (not welcome) writes nothing.
        if (welcome && kind == UpdateKind.Linux && LinuxInstall.AppImage is { } image)
        {
            try
            {
                LinuxMenuEntry.Write(image, Path.Combine(Environment.GetEnvironmentVariable("APPDIR")!, "usb-helper.svg"), LinuxMenuEntry.DataHome);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                log.Add($"The app menu entry could not be written: {e.Message}");
            }
        }
        // A pinned taskbar button otherwise keeps the icon of the version before. A screenshot run (not welcome) writes nothing.
        if (welcome && kind == UpdateKind.Msi)
        {
            try
            {
                PinnedIcon.RefreshOnce(Path.Combine(Path.GetDirectoryName(SettingsFile.Default.Path)!, "icon-version.txt"), AppVersion.Current, PinnedIcon.Refresh);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                log.Add($"The taskbar icon could not be refreshed: {e.Message}");
            }
        }
        // The script reports a failed install, after this app had quit, through a file the next start reads.
        var lastFailure = kind switch
        {
            UpdateKind.Msi => MsiInstall.TakeFailure(UpdateFolder, AppVersion.Current),
            UpdateKind.MacOs => MacOsInstall.TakeFailure(MacOsUpdateFolder),
            UpdateKind.Linux => MacOsInstall.TakeFailure(UpdateFolder),
            _ => null,
        };
        if (lastFailure != null)
        {
            log.Add($"The last update could not be installed: {lastFailure}");
        }
        var http = UpdateCheck.Client();
        settings.AppUpdates = kind != UpdateKind.Store;
        var viewModel = new MainViewModel(platform.ReadIdentity(), platform.ReadMonitors, log, settings)
        {
            ReadsDisplaysInBackground = true,
            Update = kind == UpdateKind.Store ? null : new UpdateViewModel(http, AppVersion.Current, kind, kind == UpdateKind.MacOs ? MacOsUpdateFolder : UpdateFolder,
                file => Install(kind, file, bundle, desktop), page => OpenPage(page, desktop, log), log, UpdateCheckTimeout, settings, cannotInstall, lastFailure),
        };
        if (viewModel.Update is { } update)
        {
            update.Step = step => viewModel.Aliveness.Switched(step); // #633: update steps on the strip
        }
        if (kind == UpdateKind.Store && StorePro.Create() is { } store)
        {
            // #724: the free add-on "USB-Helper Pro" unlocks Pro in the Store app; the Store keeps the licence.
            viewModel.Unlock.Store = store;
            viewModel.Unlock.Window = () => desktop.MainWindow?.TryGetPlatformHandle()?.Handle ?? 0;
            _ = viewModel.Unlock.CheckStoreAsync();
        }
        // GitHub sign-in outside the Store (Settings hides it there), and retired codes. Null until the server is set up.
        viewModel.Unlock.OpenLink = page => OpenPage(page, desktop, log);
        viewModel.Unlock.Server = ProServer.Create();
        _ = viewModel.Unlock.CheckRetiredAsync();
        // #587: the Speed test reads counters only while a test runs, once a second, on a timer of the UI thread.
        viewModel.Tests.Reader = platform.Throughput;
        viewModel.Tests.Ticker = Tick;
        if (OperatingSystem.IsMacOS())
        {
            viewModel.Tests.KeepAwake = UsbHelper.Detection.MacOS.MacThroughputReader.KeepAwake; // #848: no App Nap during a test
        }
        // #341: "Restart" starts the installed version, then this one closes.
        viewModel.RestartRequested = () => Restart(desktop, log);
        viewModel.WelcomeAtStart = welcome && settings.Usage == null; // before the database fills in the ticks
        var standards = new StandardsUpdate(http, AppVersion.Current, StandardsUpdate.NextTo(SettingsFile.Default.Path), log, DatabaseUpdateTimeout, settings, EmbeddedDatabase.Version());
        var databaseUpdate = new DatabaseUpdate(http, AppVersion.Current, cache, viewModel, log, DatabaseUpdateTimeout, settings, EmbeddedDatabase.Version());
        var standardsCache = StandardsUpdate.NextTo(SettingsFile.Default.Path);
        var content = new ContentUpdate(http, AppVersion.Current, ContentUpdate.NextTo(SettingsFile.Default.Path), log, DatabaseUpdateTimeout, settings,
            databaseUpdate, standards, () => $"{viewModel.DatabaseVersion?.Sha} {File.Exists(Path.Combine(standardsCache, "current"))}");
        _ = LoadInBackground(viewModel, log, desktop, platform, cache, content);
        // Owner 2026-12-27: Refresh and "Check for updates" look for new content as the start does.
        void CheckContent() => _ = content.CheckAsync();
        viewModel.UserRefreshed += () =>
        {
            CheckContent();
            _ = viewModel.Update?.CheckOnRefreshAsync();
        };
        if (viewModel.Update is { } asked)
        {
            asked.Asked += CheckContent;
        }
        return viewModel;
    }

    // Runs the work every interval on the UI thread until disposed. The work itself skips a step while its last one still runs.
    private static IDisposable Tick(TimeSpan interval, Func<Task> work)
    {
        var timer = new DispatcherTimer { Interval = interval };
        timer.Tick += (_, _) => _ = work();
        timer.Start();
        return new Stopper(timer.Stop);
    }

    private sealed class Stopper(Action stop) : IDisposable
    {
        public void Dispose() => stop();
    }

    // The .msi of an update is kept here, not in %TEMP%, which Windows empties: Windows Installer needs the installed
    // version's .msi to remove it at the next upgrade or an uninstall from Apps (#222).
    private static string UpdateFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "USB-helper-installer");

    // The macOS update's .dmg (#450), in the user's own temp folder; the install script deletes it when done.
    private static string MacOsUpdateFolder => Path.Combine(Path.GetTempPath(), "USB-helper-update");

    // GitHub's answer within this time, or the check is skipped (#111). It runs in the background, so a slow line gets time.
    private static readonly TimeSpan UpdateCheckTimeout = TimeSpan.FromSeconds(10);

    // The database check and download of about 30 small files (#290), in the background.
    private static readonly TimeSpan DatabaseUpdateTimeout = TimeSpan.FromSeconds(30);

    // The portable app's update (#131): the release page in the default browser. A browser that does not open is logged.
    private static async void OpenPage(Uri page, IClassicDesktopStyleApplicationLifetime desktop, EventLog log)
    {
        if (desktop.MainWindow is not { } window || !await window.Launcher.LaunchUriAsync(page))
        {
            log.Add($"The browser could not open {page}");
        }
    }

    // Runs the downloaded .msi, which upgrades this install in place and starts the new version when it is done (#124,
    // #147), or on macOS the script that swaps in the app from the .dmg once this one has quit (#450); then closes this
    // app so its files can be replaced.
    private static void Install(UpdateKind kind, string file, string? bundle, IClassicDesktopStyleApplicationLifetime desktop)
    {
        var start = kind == UpdateKind.Linux ? LinuxInstall.StartInfo(Environment.ProcessId, file, LinuxInstall.AppImage!)
            : bundle != null ? MacOsInstall.StartInfo(Environment.ProcessId, file, bundle) : MsiInstall.StartInfo(file);
        if (kind == UpdateKind.Msi)
        {
            MsiInstall.Expect(file);
        }
        Process.Start(start)!.Dispose();
        desktop.Shutdown();
    }

    // The app as installed now: its own executable, which a newer install has replaced. When it cannot start, this one
    // stays open and the log says why.
    private static void Restart(IClassicDesktopStyleApplicationLifetime desktop, EventLog log)
    {
        try
        {
            // An AppImage runs from a mount that goes away with this process: start the file itself.
            if ((LinuxInstall.AppImage ?? Environment.ProcessPath) is not { } path)
            {
                log.Add("The installed version could not be started: the app's own path is unknown");
                return;
            }
            Program.ReleaseInstance();
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = false })!.Dispose();
            desktop.Shutdown();
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            log.Add($"The installed version could not be started: {e.Message}");
            if (desktop.MainWindow is MainWindow window)
            {
                Program.ReclaimInstance(() => Dispatcher.UIThread.Post(window.BringUp));
            }
        }
    }

    private static async Task LoadUnavailable(MainViewModel viewModel, EventLog log, PlatformServices platform, DatabaseCache cache)
    {
        await LoadDatabase(viewModel, log, cache);
        viewModel.IsLoading = false;
        viewModel.Notice = Strings.DetectionUnavailable;
        log.Add($"USB detection is not available on {platform.Name} yet"); // After the database result, as on Windows.
    }

    // The database is built into the app (#102), or a newer one was downloaded (#290); every problem of the built-in one
    // ends up in the window's database error list.
    private static async Task LoadDatabase(MainViewModel viewModel, EventLog log, DatabaseCache cache)
    {
        log.Add("Loading database");
        // The log is only written on the UI thread: why a downloaded database is not used is copied over after.
        var notes = new EventLog();
        // The newest format that loads (#334); there is no setting for it (#389).
        var (database, errors, version, format) = await Task.Run(() =>
            DatabaseUpdate.LoadAtStart(cache.Folder, EmbeddedDatabase.Files(), EmbeddedDatabase.Version(), notes));
        foreach (var note in notes.Entries)
        {
            log.Add(note.Text);
        }
        viewModel.DatabaseFormat = format ?? DatabaseFormats.Newest;
        viewModel.OtherFormats = [.. EmbeddedDatabase.Files().Keys.Where(each => each != viewModel.DatabaseFormat).Order()];
        viewModel.LoadDatabase(database, errors, version);
    }

    // Each stage runs off the UI thread, so the window stays responsive and shows what it is reading. Refresh (#206)
    // reads the tree again the same way and replaces the change watcher with one that follows the new tree.
    // The database update (#290) starts once the database in use is loaded, next to the update check and the tree's read.
    private static async Task LoadInBackground(
        MainViewModel viewModel, EventLog log, IClassicDesktopStyleApplicationLifetime desktop, PlatformServices platform, DatabaseCache cache,
        ContentUpdate content)
    {
        await LoadDatabase(viewModel, log, cache);
        _ = content.CheckAsync();
        IDisposable? watch = null;
        var generation = 0;
        desktop.Exit += (_, _) => watch?.Dispose();
        async Task Read()
        {
            watch?.Dispose();
            watch = null;
            // Changes the old watcher already posted belong to the old tree: they are dropped.
            var current = ++generation;
            viewModel.Notice = null;
            watch = await ReadTree(viewModel, log, platform, changes => Dispatcher.UIThread.Post(() =>
            {
                if (current == generation && !viewModel.IsViewing)
                {
                    viewModel.Apply(changes);
                }
            }), answers => Dispatcher.UIThread.Post(() =>
            {
                if (current == generation && !viewModel.IsViewing)
                {
                    log.Add(answers ? "USB changes can be read again" : WatcherAnswering.LastError is { } error ? $"USB changes cannot be read: {error.GetType().Name}: {error.Message}" : "USB changes cannot be read");
                    viewModel.Aliveness.Answering = answers;
                }
            }));
            // A new watch starts answering (#472); without one, live updates are off and the strip says so (#473).
            viewModel.Aliveness.Answering = watch != null;
        }
        viewModel.RefreshRequested += () => _ = Read();
        await Read();
    }

    // Reads the USB tree and the displays, shows them, and starts following changes. The watcher, or null when the
    // tree could not be read or changes cannot be followed.
    private static async Task<IDisposable?> ReadTree(
        MainViewModel viewModel, EventLog log, PlatformServices platform, Action<IReadOnlyList<UsbChange>> onChanges, Action<bool> onAnswering)
    {
        var detector = platform.Detector;
        IReadOnlyList<UsbNode> tree;
        try
        {
            log.Add("Reading USB devices");
            tree = await Task.Run(detector.Enumerate);
            log.Add("Reading displays");
            viewModel.ReadingDisplays();
            var monitors = await Task.Run(platform.ReadMonitors);
            viewModel.Load(tree, monitors);
        }
        catch (Exception e)
        {
            // Nothing else observes this task: every failure must end the loading state and be shown.
            log.Add($"USB detection failed: {e.Message}");
            viewModel.IsLoading = false;
            viewModel.Notice = string.Format(CultureInfo.CurrentCulture, Strings.DetectionFailed, e.Message);
            return null;
        }
        try
        {
            var watch = detector.Watch(tree, onChanges, onAnswering);
            log.Add("Following USB changes");
            return watch;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            // The tree stays visible; it just does not follow changes.
            log.Add($"Live updates are off: {e.Message}");
            viewModel.Notice = string.Format(CultureInfo.CurrentCulture, Strings.LiveUpdatesOff, e.Message);
            return null;
        }
    }
}
