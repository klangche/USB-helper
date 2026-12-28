using System.Text.RegularExpressions;
using UsbHelper.Core.Detection;

namespace UsbHelper.Detection.Linux;

/// <summary>
/// The USB4 and Thunderbolt routers of each USB controller, from <c>/sys/bus/thunderbolt</c>
/// (https://www.kernel.org/doc/Documentation/ABI/testing/sysfs-bus-thunderbolt). As on Windows (#332), a controller is
/// linked to the host routers on its own PCI device, and gets the deepest router of any of them: the system does not say
/// which port of that PCI device a USB device is on. Routers are not USB hubs and add no tier.
/// </summary>
internal static partial class LinuxUsb4
{
    /// <summary>One host router: the PCI device it is on, the depth and names of the routers below it, and its link's rate.</summary>
    internal sealed record Host(string Slot, int Depth, IReadOnlyList<string> Names, Usb4LinkRate? Rate);

    public static IReadOnlyList<Host> Read(string sys)
    {
        var devices = new DirectoryInfo(Path.Combine(sys, "bus", "thunderbolt", "devices"));
        if (!devices.Exists)
        {
            return [];
        }
        try
        {
            // The entries are links: a domain's folder lies inside its PCI device, a router inside the router before it.
            var paths = devices.EnumerateFileSystemInfos()
                .Select(link => link.ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? link.FullName)
                .ToList();
            var hosts = new List<Host>();
            foreach (var host in paths.Where(path => HostRouter().IsMatch(Path.GetFileName(path))))
            {
                if (Slot(Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(host)))) is not { } slot)
                {
                    continue;
                }
                // A connected computer has a router's name, but the kernel gives it another device type. (Not every router has
                // "authorized": some security levels hide it.)
                var routers = paths.Where(path => path.StartsWith(host + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                        && Router().IsMatch(Path.GetFileName(path)) && IsRouter(path))
                    .Select(path => (Path: path, Depth: path[host.Length..].Split(Path.DirectorySeparatorChar).Count(part => Router().IsMatch(part))))
                    .OrderBy(router => router.Path, StringComparer.Ordinal)
                    .ToList();
                var nearest = routers.Where(router => router.Depth == 1).ToList();
                hosts.Add(new Host(
                    slot,
                    routers.Select(router => router.Depth).DefaultIfEmpty(0).Max(),
                    [.. routers.Select(router => Text(router.Path, "device_name")).OfType<string>()],
                    nearest is [var only] ? Rate(only.Path) : null));
            }
            return hosts;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return []; // unplugged during the read: not read, never zero
        }
    }

    /// <summary>The controller's routers, their names for the log and the rate of the one link; nulls when no host router is on its PCI device.</summary>
    public static (int? Routers, string? Link, Usb4LinkRate? Rate) Link(IReadOnlyList<Host> hosts, string controller)
    {
        var slot = Slot(controller);
        var linked = hosts.Where(host => host.Slot == slot).ToList();
        if (linked.Count == 0)
        {
            return (null, null, null);
        }
        var names = linked.SelectMany(host => host.Names).ToList();
        var rate = linked.Where(host => host.Depth > 0).ToList() is [var used] ? used.Rate : null;
        return (linked.Max(host => host.Depth), names.Count > 0 ? $"USB4 link: {string.Join(", ", names)}" : "USB4 link: no device routers", rate);
    }

    private static bool IsRouter(string folder) =>
        Text(folder, "uevent")?.Split('\n').Contains("DEVTYPE=thunderbolt_device") == true;

    // "0000:00:0d.2" is function 2 of the PCI device "0000:00:0d"; null for anything else.
    private static string? Slot(string? device) =>
        device != null && PciAddress().Match(device) is { Success: true } match ? match.Groups[1].Value : null;

    // "20.0 Gb/s" per lane. rx_lanes or tx_lanes of 3 is the asymmetric link: two lanes, one pair turned around.
    private static Usb4LinkRate? Rate(string router)
    {
        int? gbps = Text(router, "rx_speed") switch { "10.0 Gb/s" => 10, "20.0 Gb/s" => 20, "40.0 Gb/s" => 40, _ => null };
        return Text(router, "tx_speed") != Text(router, "rx_speed") ? null : (Text(router, "rx_lanes"), Text(router, "tx_lanes")) switch
        {
            ("1", "1") => Usb4LinkRate.Create(gbps, 1, false),
            ("2", "2") => Usb4LinkRate.Create(gbps, 2, false),
            ("3", "1") or ("1", "3") => Usb4LinkRate.Create(gbps, 2, true),
            _ => null,
        };
    }

    private static string? Text(string folder, string file)
    {
        try
        {
            return File.ReadAllText(Path.Combine(folder, file)).Trim() is { Length: > 0 } text ? text : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    [GeneratedRegex("^[0-9]+-0$")]
    private static partial Regex HostRouter();

    [GeneratedRegex("^[0-9]+-[0-9a-f]*[1-9a-f][0-9a-f]*$")]
    private static partial Regex Router();

    [GeneratedRegex(@"^([0-9a-f]{4}:[0-9a-f]{2}:[0-9a-f]{2})\.[0-7]$")]
    private static partial Regex PciAddress();
}
