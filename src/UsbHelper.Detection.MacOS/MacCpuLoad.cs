using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace UsbHelper.Detection.MacOS;

/// <summary>The computer's cumulative processor time on macOS, from the kernel's own counters (host_statistics).</summary>
[SupportedOSPlatform("macos")]
public static partial class MacCpuLoad
{
    private const string System = "/usr/lib/libSystem.B.dylib";
    private const int HostCpuLoadInfo = 3;

    /// <summary>Busy and total ticks since boot; null when the system does not answer.</summary>
    public static (ulong Busy, ulong Total)? Read()
    {
        try
        {
            var ticks = new uint[4]; // user, system, idle, nice
            var count = (uint)ticks.Length;
            if (host_statistics(mach_host_self(), HostCpuLoadInfo, ticks, ref count) != 0)
            {
                return null;
            }
            ulong total = 0;
            foreach (var tick in ticks)
            {
                total += tick;
            }
            return (total - ticks[2], total);
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
    }

    [LibraryImport(System)]
    private static partial uint mach_host_self();

    [LibraryImport(System)]
    private static partial int host_statistics(uint host, int flavor, [Out] uint[] info, ref uint count);
}
