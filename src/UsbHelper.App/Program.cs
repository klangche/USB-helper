using Avalonia;

namespace UsbHelper.App;

class Program
{
    [STAThread]
    public static void Main(string[] args) => BuildAvaloniaApp()
        .StartWithClassicDesktopLifetime(args);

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
