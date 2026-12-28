using Avalonia;
using UsbHelper.App.Update;
using UsbHelper.Detection.MacOS;

namespace UsbHelper.App;

class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // The second process that reads an audio device's descriptor on macOS: nothing of the app starts in it.
        if (args is [MacAudioDescriptors.Argument, var entry] && OperatingSystem.IsMacOS())
        {
            return MacAudioDescriptors.RunHelper(entry);
        }
        if (OperatingSystem.IsMacOS() && Path.GetFileNameWithoutExtension(Environment.ProcessPath) != "dotnet")
        {
            MacAudioDescriptors.HelperPath = Environment.ProcessPath;
        }
        // One running app per install (#1366): a second start shows the first one's window and ends here, before it would
        // touch the running one's crash log. A screenshot run is a tool, so it starts beside the app.
        using var instance = ScreenshotRequest.Parse(args) == null ? SingleInstance.Start(SettingsFolder, Install) : null;
        if (instance == null && ScreenshotRequest.Parse(args) == null)
        {
            return 0;
        }
        Instance = instance;
        // The log on disk: a run that ends without reaching the line below is offered as a crash report at the next start.
        var crash = CrashLog.Current = CrashLog.Open();
        AppDomain.CurrentDomain.UnhandledException += (_, e) => crash.Unhandled(e.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, e) => crash.Unobserved(e.Exception);
        var code = BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        crash.Clean();
        return code;
    }

    /// <summary>This run's claim to be the only one of its install; null in a screenshot run.</summary>
    internal static SingleInstance? Instance { get; private set; }

    internal static string SettingsFolder => Path.GetDirectoryName(Settings.SettingsFile.Default.Path)!;

    // An AppImage runs from a new mount each time, so there the file itself is the install. On macOS it is the bundle, not
    // the folder of the chip in use: a start under Rosetta is the same app.
    internal static string Install => LinuxInstall.AppImage
        ?? (OperatingSystem.IsMacOS() ? MacOsInstall.Bundle(AppContext.BaseDirectory) : null)
        ?? AppContext.BaseDirectory;

    // "Restart": the new process must be able to claim the install while this one is still here.
    internal static void ReleaseInstance() => Instance?.Dispose();

    // The restart failed, so this run stays: claim the install again.
    internal static void ReclaimInstance(Action show)
    {
        Instance = SingleInstance.Start(SettingsFolder, Install);
        Instance?.OnShow(show);
    }

    // Also used by the Avalonia designer.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            // macOS: no Services, Hide or About Avalonia items (#180); the app menu is MacNativeMenu.SetAppMenu.
            .With(new MacOSPlatformOptions { DisableDefaultApplicationMenuItems = true })
            // Menus and flyouts draw inside the window, not as popup windows: a second surface stalled the render loop
            // and froze the aliveness strip while a menu was open (#616).
            .With(new Win32PlatformOptions { OverlayPopups = true })
            .With(new AvaloniaNativePlatformOptions { OverlayPopups = true })
            .LogToTrace();
}
