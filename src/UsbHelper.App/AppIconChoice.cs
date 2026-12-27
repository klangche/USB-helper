using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform;
using UsbHelper.App.ViewModels;

namespace UsbHelper.App;

public partial class App
{
    private WindowIcon? windowIcon;

    /// <summary>
    /// Puts the chosen icon on every window (Windows and Linux: title bar and taskbar) and in the Dock (macOS), live. No
    /// installed file is changed, so the Start menu, Finder and pinned shortcuts keep the standard icon.
    /// </summary>
    internal void FollowAppIcon(SettingsViewModel settings)
    {
        Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) =>
        {
            if (windowIcon != null)
            {
                window.Icon = windowIcon;
            }
        });
        settings.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SettingsViewModel.AppIcon))
            {
                ApplyAppIcon(settings);
            }
        };
        ApplyAppIcon(settings);
    }

    private void ApplyAppIcon(SettingsViewModel settings)
    {
        var own = settings.IsOwnIcon ? settings.OwnIconPreview : null;
        try
        {
            using var stream = own != null ? new MemoryStream(own) : Asset(settings.IsTextIcon ? "usb-helper-text.ico" : "usb-helper.ico");
            windowIcon = new WindowIcon(stream);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
            return; // A picture that no longer decodes leaves the icon as it is.
        }
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            foreach (var window in desktop.Windows)
            {
                window.Icon = windowIcon;
            }
        }
        if (OperatingSystem.IsMacOS())
        {
            byte[]? dock = own;
            if (settings.IsTextIcon)
            {
                using var stream = Asset("usb-helper-text-mac.png");
                using var copy = new MemoryStream();
                stream.CopyTo(copy);
                dock = copy.ToArray();
            }
            MacDockIcon.Set(dock); // Null: the bundle's own icon again.
        }
    }

    private static Stream Asset(string name) => AssetLoader.Open(new Uri($"avares://UsbHelper/Assets/{name}"));
}

// NSApplication's applicationIconImage: the Dock and app switcher picture while the app runs.
internal static class MacDockIcon
{
    private const string ObjC = "/usr/lib/libobjc.A.dylib";

    public static void Set(byte[]? png)
    {
        var application = Send(Class("NSApplication"), Selector("sharedApplication"));
        nint image = 0;
        if (png != null)
        {
            var data = Send(Class("NSData"), Selector("dataWithBytes:length:"), png, png.Length);
            image = Send(Send(Class("NSImage"), Selector("alloc")), Selector("initWithData:"), data);
        }
        Send(application, Selector("setApplicationIconImage:"), image);
        if (image != 0)
        {
            Send(image, Selector("release"));
        }
    }

    [DllImport(ObjC, EntryPoint = "objc_getClass", CharSet = CharSet.Ansi, BestFitMapping = false, ThrowOnUnmappableChar = true)]
    private static extern nint Class(string name);

    [DllImport(ObjC, EntryPoint = "sel_registerName", CharSet = CharSet.Ansi, BestFitMapping = false, ThrowOnUnmappableChar = true)]
    private static extern nint Selector(string name);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern nint Send(nint receiver, nint selector);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern nint Send(nint receiver, nint selector, nint argument);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern nint Send(nint receiver, nint selector, byte[] bytes, nint length);
}
