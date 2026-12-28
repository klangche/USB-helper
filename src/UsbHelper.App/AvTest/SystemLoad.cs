using System.Runtime.InteropServices;
using UsbHelper.Core.AvTest;

namespace UsbHelper.App.AvTest;

/// <summary>Reads how much processor time the whole computer has used (#922). The same question on Windows, macOS and Linux.</summary>
public static class SystemLoad
{
    /// <summary>The computer's cumulative processor time now; null where the system does not tell.</summary>
    public static CpuTimes? Read()
    {
        if (OperatingSystem.IsWindows())
        {
            return Windows();
        }
        if (OperatingSystem.IsMacOS() && UsbHelper.Detection.MacOS.MacCpuLoad.Read() is { } times)
        {
            return new CpuTimes(times.Busy, times.Total);
        }
        if (OperatingSystem.IsLinux() && UsbHelper.Detection.Linux.LinuxCpuLoad.Read() is { } linux)
        {
            return new CpuTimes(linux.Busy, linux.Total);
        }
        return null;
    }

    private static CpuTimes? Windows()
    {
        try
        {
            // Kernel time includes the idle time.
            return GetSystemTimes(out var idle, out var kernel, out var user) ? new CpuTimes(kernel + user - idle, kernel + user) : null;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);
}
