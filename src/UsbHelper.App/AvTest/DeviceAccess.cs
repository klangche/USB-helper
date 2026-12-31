namespace UsbHelper.App.AvTest;

/// <summary>Windows does not allow this app the camera or the microphone.</summary>
public sealed class DeviceDeniedException(string message) : InvalidOperationException(message);

/// <summary>
/// The app never asks for the camera or the microphone itself (owner 2026-12-31): only the system does. Here the app only
/// reads whether Windows has them switched off, or refused them, so it can say why there is no picture or sound.
/// </summary>
public static class DeviceAccess
{
    /// <summary>The names Windows uses for the two in its privacy settings.</summary>
    public const string Camera = "webcam";

    public const string Microphone = "microphone";

    public static DeviceDeniedException Denied(string device) =>
        new($"the {(device == Camera ? "camera" : "microphone")} is not allowed (Windows Settings, Privacy and security)");

    /// <summary>Throws <see cref="DeviceDeniedException"/> when a Windows switch is off for the installed app.</summary>
    public static void Require(string device)
    {
#if WINDOWS
        // The Store app has its own switch in Windows, and these are not it: opening the device says what is wrong there.
        if (OperatingSystem.IsWindows() && !Update.UpdateKinds.IsPackaged() && SwitchedOff(device))
        {
            throw Denied(device);
        }
#endif
    }

#if WINDOWS
    // Windows' privacy switches: for the whole computer, for the user, and for desktop apps.
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static bool SwitchedOff(string device)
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
        return false;
    }
#endif
}
