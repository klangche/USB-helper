using System.Globalization;

namespace UsbHelper.Detection.Linux;

/// <summary>The whole computer's cumulative processor time, from the first line of <c>/proc/stat</c>.</summary>
public static class LinuxCpuLoad
{
    public static (ulong Busy, ulong Total)? Read()
    {
        try
        {
            return Parse(File.ReadLines("/proc/stat").FirstOrDefault());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // "cpu  user nice system idle iowait irq softirq steal guest guest_nice". Guest time is already in user and nice.
    internal static (ulong Busy, ulong Total)? Parse(string? line)
    {
        var fields = line?.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (fields is not ["cpu", _, _, _, _, _, ..])
        {
            return null;
        }
        ulong total = 0, idle = 0;
        for (var i = 1; i < Math.Min(fields.Length, 9); i++)
        {
            if (!ulong.TryParse(fields[i], NumberStyles.None, CultureInfo.InvariantCulture, out var value))
            {
                return null;
            }
            total += value;
            if (i is 4 or 5) // idle and iowait
            {
                idle += value;
            }
        }
        return (total - idle, total);
    }
}
