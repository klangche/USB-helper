using System.Text;
using UsbHelper.Core.Detection;

namespace UsbHelper.Detection.Linux;

/// <summary>
/// The active monitors, from the graphics driver's connectors in <c>/sys/class/drm</c>. Needs no root and no desktop
/// session. A DisplayPort tunnelled over USB4 looks like any DisplayPort here.
/// </summary>
public static class LinuxDisplayReader
{
    /// <summary>Null when the monitors are unknown: no graphics driver lists a connector.</summary>
    public static IReadOnlyList<DisplayMonitor>? ReadMonitors() => ReadMonitors("/sys");

    internal static IReadOnlyList<DisplayMonitor>? ReadMonitors(string sys)
    {
        var drm = Path.Combine(sys, "class", "drm");
        if (!Directory.Exists(drm))
        {
            return null;
        }
        // cardN-TYPE-M is a connector; cardN and renderD128 are not.
        // "Unknown" is the firmware's picture without a real graphics driver: it says nothing about what is connected.
        var connectors = Directory.EnumerateDirectories(drm, "card*-*").Order(StringComparer.Ordinal)
            .Where(connector => !Type(connector).StartsWith("Unknown", StringComparison.Ordinal)).ToList();
        return connectors.Count == 0 ? null : [.. connectors.Where(IsActive).Select(Monitor).OfType<DisplayMonitor>()];
    }

    private static bool IsActive(string connector) => Text(connector, "status") == "connected" && Text(connector, "enabled") == "enabled";

    private static DisplayMonitor? Monitor(string connector)
    {
        var id = Path.GetFileName(connector);
        var type = Type(connector);
        if (type.StartsWith("Writeback", StringComparison.Ordinal))
        {
            return null; // the driver writing a picture to memory, not a display
        }
        // DisplayLink adapters (their evdi and udl drivers) name their connectors like real ones.
        var output = Driver(connector) is "evdi" or "udl" ? MonitorOutput.Indirect : type.Split('-')[0] switch
        {
            "eDP" or "LVDS" or "DSI" => MonitorOutput.Internal,
            "HDMI" => MonitorOutput.Hdmi,
            "DP" => MonitorOutput.DisplayPort,
            "DVI" => MonitorOutput.Dvi,
            "VGA" => MonitorOutput.Vga,
            "Virtual" => MonitorOutput.Virtual,
            _ => MonitorOutput.Other,
        };
        return new DisplayMonitor(id, Name(connector), output);
    }

    private static string Type(string connector) => Path.GetFileName(connector) is var name ? name[(name.IndexOf('-') + 1)..] : "";

    // cardN/device/driver is a link to the graphics driver.
    private static string? Driver(string connector)
    {
        var card = Path.GetFileName(connector).Split('-')[0];
        var link = new DirectoryInfo(Path.Combine(Path.GetDirectoryName(connector)!, card, "device", "driver"));
        return link.LinkTarget is { } target ? Path.GetFileName(target) : null;
    }

    // The EDID's display product name: an 18-byte descriptor starting 00 00 00 FC, text from byte 5, ended by a newline
    // (VESA E-EDID, section 3.10.3). The four descriptors of the base block start at byte 54.
    private static string? Name(string connector)
    {
        byte[] edid;
        try
        {
            edid = File.ReadAllBytes(Path.Combine(connector, "edid"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
        for (var at = 54; at + 18 <= Math.Min(edid.Length, 126); at += 18)
        {
            if (edid.AsSpan(at, 4).SequenceEqual<byte>([0, 0, 0, 0xFC]))
            {
                return Encoding.ASCII.GetString(edid, at + 5, 13).Split('\n')[0].Trim() is { Length: > 0 } name ? name : null;
            }
        }
        return null;
    }

    private static string? Text(string folder, string file)
    {
        try
        {
            return File.ReadAllText(Path.Combine(folder, file)).Trim();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
