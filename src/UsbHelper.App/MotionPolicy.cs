using System.Diagnostics;
using System.Runtime.InteropServices;

namespace UsbHelper.App;

/// <summary>Whether the operating system asks for reduced motion (Windows animations off, macOS Reduce motion, GNOME animations off). Read once.</summary>
internal static class MotionPolicy
{
    private const uint SpiGetClientAreaAnimation = 0x1042;

    public static bool Reduced { get; private set; } = Detect();

    /// <summary>How many times slower the status panel moves: 1, except while a screenshot run records it.</summary>
    internal static double Slowdown { get; set; } = 1;

    /// <summary>A screenshot run that records motion keeps it on, whatever the CI runner's own setting.</summary>
    internal static void KeepMotionForRecording() => Reduced = false;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SystemParametersInfo(uint action, uint param, ref bool value, uint winIni);

    private static bool Detect()
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                var animations = true;
                return SystemParametersInfo(SpiGetClientAreaAnimation, 0, ref animations, 0) && !animations;
            }
            if (OperatingSystem.IsMacOS())
            {
                using var process = Process.Start(new ProcessStartInfo("defaults", "read com.apple.universalaccess reduceMotion")
                {
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                });
                if (process is null)
                {
                    return false;
                }
                var output = process.StandardOutput.ReadToEnd().Trim();
                process.WaitForExit(1000);
                return output == "1";
            }
            if (OperatingSystem.IsLinux())
            {
                // GNOME and desktops that share its settings. Elsewhere there is no one setting: the motion stays.
                using var process = Process.Start(new ProcessStartInfo("gsettings", "get org.gnome.desktop.interface enable-animations")
                {
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                });
                if (process is null)
                {
                    return false;
                }
                var output = process.StandardOutput.ReadToEnd().Trim();
                process.WaitForExit(1000);
                return output == "false";
            }
        }
        catch (Exception)
        {
            // Unknown: keep the motion, which is subtle.
        }
        return false;
    }
}
