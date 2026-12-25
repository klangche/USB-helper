using Avalonia;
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
        // The log on disk: a run that ends without reaching the line below is offered as a crash report at the next start.
        var crash = CrashLog.Current = CrashLog.Open();
        AppDomain.CurrentDomain.UnhandledException += (_, e) => crash.Unhandled(e.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, e) => crash.Unobserved(e.Exception);
        var code = BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        crash.Clean();
        return code;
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
