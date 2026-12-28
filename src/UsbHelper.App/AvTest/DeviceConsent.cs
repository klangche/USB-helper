namespace UsbHelper.App.AvTest;

/// <summary>A camera or microphone that may not be opened. <see cref="BySystem"/>: Windows' own switch is off.</summary>
public sealed class DeviceDeniedException(string message, bool bySystem) : InvalidOperationException(message)
{
    public bool BySystem { get; } = bySystem;
}

/// <summary>
/// The app's own question before it first opens a camera or a microphone (owner 2026-12-28). Only where the system does not
/// ask itself: the installed Windows app. macOS and the Store app have their own, so <see cref="Ask"/> is left null there.
/// </summary>
public static class DeviceConsent
{
    /// <summary>The names Windows uses for the two in its privacy settings.</summary>
    public const string Camera = "webcam";

    public const string Microphone = "microphone";

    /// <summary>Shows the question, or says yes at once when it was answered yes before.</summary>
    public static Func<string, Task<bool>>? Ask { get; set; }

    private static readonly SemaphoreSlim Gate = new(1, 1);

    // A no is kept until the person picks a device or starts a test again, so a retrying test never asks over and over.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> Declined = new();

    public static void AskAgain(string device) => Declined.TryRemove(device, out _);

    /// <summary>Returns when the device may be opened; throws <see cref="DeviceDeniedException"/> when not.</summary>
    public static async Task RequireAsync(string device)
    {
        if (Ask is not { } ask)
        {
            return;
        }
        var name = device == Camera ? "camera" : "microphone";
        if (SwitchedOffInWindows(device))
        {
            throw new DeviceDeniedException($"the {name} is not allowed (Windows Settings, Privacy and security)", bySystem: true);
        }
        await Gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!Declined.ContainsKey(device) && await ask(device).ConfigureAwait(false))
            {
                return;
            }
            Declined[device] = true;
        }
        finally
        {
            Gate.Release();
        }
        throw new DeviceDeniedException($"the {name} is not allowed (you said no; choose it again to be asked)", bySystem: false);
    }

    // Windows' privacy switches: for the whole computer, for the user, and for desktop apps.
    private static bool SwitchedOffInWindows(string device)
    {
#if WINDOWS
        if (OperatingSystem.IsWindows())
        {
            var path = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\" + device;
            foreach (var root in new[] { Microsoft.Win32.Registry.LocalMachine, Microsoft.Win32.Registry.CurrentUser })
            {
                foreach (var subkey in new[] { path, path + @"\NonPackaged" })
                {
                    try
                    {
                        using var key = root.OpenSubKey(subkey);
                        if (key?.GetValue("Value") as string == "Deny")
                        {
                            return true;
                        }
                    }
                    catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
                    {
                        // Cannot be read: opening the device will say what is wrong.
                    }
                }
            }
        }
#endif
        return false;
    }
}
