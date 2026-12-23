using System.Diagnostics;
using System.Runtime.InteropServices;

namespace UsbHelper.App;

/// <summary>Whether the operating system asks for reduced motion (Windows animations off, macOS Reduce motion). Read once.</summary>
internal static class MotionPolicy
{
    private const uint SpiGetClientAreaAnimation = 0x1042;

    public static bool Reduced { get; } = Detect();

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
        }
        catch (Exception)
        {
            // Unknown: keep the motion, which is subtle.
        }
        return false;
    }
}
