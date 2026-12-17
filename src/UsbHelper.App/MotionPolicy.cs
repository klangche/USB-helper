using System.Diagnostics;
using System.Runtime.InteropServices;

namespace UsbHelper.App;

/// <summary>
/// Whether to skip motion: when the operating system asks for reduced motion (Windows animations off, macOS Reduce motion; read once),
/// or when this machine is too slow for it (<see cref="LoadMonitor"/> switches the lighter mode on and off).
/// </summary>
internal static class MotionPolicy
{
    private const uint SpiGetClientAreaAnimation = 0x1042;

    private static readonly bool System = Detect();

    public static bool Reduced => System || Lighter;

    /// <summary>The lighter mode: motion off and the live strip at a lower frame rate, because the UI thread is struggling.</summary>
    public static bool Lighter { get; private set; }

    /// <summary>Raised on the UI thread when <see cref="Lighter"/> changes.</summary>
    public static event Action? LighterChanged;

    internal static void SetLighter(bool on)
    {
        if (Lighter == on)
        {
            return;
        }
        Lighter = on;
        LighterChanged?.Invoke();
    }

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
