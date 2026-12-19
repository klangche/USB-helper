namespace UsbHelper.Core.AvTest;

/// <summary>Cumulative processor time of the whole computer: busy and total, in any one unit (#922).</summary>
public readonly record struct CpuTimes(ulong Busy, ulong Total);

/// <summary>
/// How busy the computer itself was during a test (#922). A test result is only honest about USB when the computer was
/// not the bottleneck, so a busy computer is said out loud next to the result. The same on Windows and macOS.
/// </summary>
public static class CpuLoad
{
    /// <summary>At or above this share of busy time the computer is called busy.</summary>
    public const double BusyPercent = 85;

    /// <summary>Percent busy between two readings; null when time did not move or a reading is missing.</summary>
    public static double? Percent(CpuTimes? start, CpuTimes? end)
    {
        if (start is not { } from || end is not { } to || to.Total <= from.Total || to.Busy < from.Busy)
        {
            return null;
        }
        return Math.Min(100, (to.Busy - from.Busy) * 100.0 / (to.Total - from.Total));
    }

    public static bool IsBusy(double? percent) => percent >= BusyPercent;
}
