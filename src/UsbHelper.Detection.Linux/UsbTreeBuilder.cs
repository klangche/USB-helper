using System.Globalization;
using UsbHelper.Core.Detection;

namespace UsbHelper.Detection.Linux;

/// <summary>
/// Turns sysfs into the operating-system-neutral tree. Linux shows one root hub per bus, so a controller's USB 2 and
/// USB 3 root hubs (usb1, usb2) become one root hub with the ports of both, as on macOS. Sources for the files read:
/// https://www.kernel.org/doc/Documentation/ABI/testing/sysfs-bus-usb.
/// </summary>
internal static class UsbTreeBuilder
{
    /// <summary>A port's over-current count that is not a fault, and the count last read with a device on it.</summary>
    internal readonly record struct PortCount(int Baseline, int? Working);

    private const int HubClass = 9;

    /// <param name="folders">Filled with the node id of each hub and device by its sysfs folder, for the throughput reader.</param>
    /// <param name="overcurrents">
    /// Each port's over-current count when it was first seen or last had a device, kept by the caller from read to read;
    /// null when the caller does not show port faults.
    /// </param>
    public static IReadOnlyList<UsbNode> Build(string sys, Dictionary<string, string>? folders = null, IDictionary<string, PortCount>? overcurrents = null)
    {
        var devices = Path.Combine(sys, "bus", "usb", "devices");
        if (!Directory.Exists(devices))
        {
            return [];
        }
        // usbN is a link to the root hub's folder, which lies inside its controller's folder.
        var controllers = new DirectoryInfo(devices).EnumerateFileSystemInfos("usb*")
            .Select(link => (Number: int.TryParse(link.Name[3..], out var n) ? n : 0, Path: Resolve(link.FullName)))
            .Where(bus => bus.Number > 0)
            .GroupBy(bus => Path.GetDirectoryName(bus.Path)!)
            .OrderBy(group => group.Min(bus => bus.Number));
        // Peers are named by their port folder, so the ids are collected while the ports are built.
        var portIds = new Dictionary<string, string>();
        var peers = new Dictionary<string, string>();
        var usb4 = LinuxUsb4.Read(sys);
        var tree = controllers.Select(group =>
        {
            var (routers, link, rate) = LinuxUsb4.Link(usb4, Path.GetFileName(group.Key));
            return Controller(group.Key, [.. group.OrderBy(bus => bus.Number)], portIds, peers, folders)
                with
            { Usb4Routers = routers, Usb4Link = link, Usb4Rate = rate };
        }).ToList();
        var companions = peers.Where(pair => portIds.ContainsKey(pair.Value)).ToDictionary(pair => pair.Key, pair => portIds[pair.Value]);
        var counts = overcurrents == null ? [] : portIds.ToDictionary(pair => pair.Value,
            pair => (Folder: pair.Key, Count: int.TryParse(Read(pair.Key, "over_current_count"), out var count) ? count : (int?)null));
        var linked = tree.Select(node => Companions(node, companions)).ToList();
        var occupied = linked.SelectMany(Nodes).Where(node => node.Kind == UsbNodeKind.Port && node.Children.Count > 0)
            .Select(node => node.Id).ToHashSet();
        return [.. linked.Select(node => Faults(node, counts, occupied, overcurrents))];
    }

    private static IEnumerable<UsbNode> Nodes(UsbNode node) => node.Children.SelectMany(Nodes).Prepend(node);

    // The kernel only counts over-current events since start and keeps no "failing now". So a port is marked when its
    // count rose while the app was watching and no device works on its connector; a device that works there again clears it.
    private static UsbNode Faults(UsbNode node, IReadOnlyDictionary<string, (string Folder, int? Count)> counts,
        IReadOnlySet<string> occupied, IDictionary<string, PortCount>? seen)
    {
        node = node with { Children = [.. node.Children.Select(child => Faults(child, counts, occupied, seen))] };
        if (seen == null || node.Kind != UsbNodeKind.Port || !counts.TryGetValue(node.Id, out var port) || port.Count is not { } count)
        {
            return node;
        }
        var works = occupied.Contains(node.Id) || (node.CompanionPortId is { } other && occupied.Contains(other));
        // A count below the one seen is a new hub on the same path.
        if (!seen.TryGetValue(port.Folder, out var known) || count < known.Baseline)
        {
            seen[port.Folder] = new PortCount(count, null);
            return node;
        }
        if (works)
        {
            // The kernel counts the event a moment before it drops the device: only a second read with the device still
            // there, at the same count, settles it.
            seen[port.Folder] = known.Working == count ? new PortCount(count, count) : known with { Working = count };
            return node;
        }
        seen[port.Folder] = known with { Working = null };
        return count > known.Baseline
            ? node with { FaultReason = FaultReason.Overcurrent, Problem = FaultReasons.Text(FaultReason.Overcurrent) }
            : node;
    }

    private static UsbNode Controller(string path, IReadOnlyList<(int Number, string Path)> buses,
        Dictionary<string, string> portIds, Dictionary<string, string> peers, Dictionary<string, string>? folders)
    {
        var name = Path.GetFileName(path);
        var id = $"usb-controller-{name}";
        var rootHubId = id + "|roothub";
        var seen = new Dictionary<string, int>();
        var ports = new List<UsbNode>();
        foreach (var (_, hub) in buses)
        {
            // The bus number changes with the order of the drivers, so the id names the kind of bus, not the number.
            var bus = BusOf(hub);
            var key = bus == UsbBus.Usb3 ? "usb3" : "usb2";
            seen[key] = seen.GetValueOrDefault(key) + 1;
            var prefix = seen[key] == 1 ? key : $"{key}.{seen[key]}";
            // Each root hub counts its ports from 1. Numbered on from the bus before, so that a number names one port.
            var before = ports.Count;
            ports.AddRange(Ports(hub, rootHubId + "|" + prefix + "-", $"{name}-{prefix}", "", bus, portIds, peers, folders)
                .Select(port => port with { PortNumber = port.PortNumber + before, Name = $"Port {port.PortNumber + before}" })
                .ToList());
        }
        var node = new UsbNode(id, UsbNodeKind.Controller, "USB controller", [new UsbNode(rootHubId, UsbNodeKind.Hub, "USB root hub", ports)]);
        return DeviceNames.FromPciList(node, Hex(path, "vendor"), Hex(path, "device"));
    }

    private static UsbBus? BusOf(string hub) => Speed(hub) switch
    {
        UsbLinkSpeed.Super or UsbLinkSpeed.SuperPlus => UsbBus.Usb3,
        null => null,
        _ => UsbBus.Usb2,
    };

    // hub: the hub's folder. portPrefix: the start of its port ids. devicePrefix and chain: what names a device below it.
    private static IEnumerable<UsbNode> Ports(string hub, string portPrefix, string devicePrefix, string chain, UsbBus? bus,
        Dictionary<string, string> portIds, Dictionary<string, string> peers, Dictionary<string, string>? folders)
    {
        var hubName = Path.GetFileName(hub);
        var isRoot = hubName.StartsWith("usb", StringComparison.Ordinal);
        var busNumber = isRoot ? hubName[3..] : hubName.Split('-')[0];
        // The hub's interface folder: 1-0:1.0 for root hub usb1, 1-1.4:1.0 for a hub.
        var interfaceFolder = Path.Combine(hub, $"{(isRoot ? busNumber + "-0" : hubName)}:1.0");
        var count = int.TryParse(Read(hub, "maxchild"), out var max) ? max : 0;
        for (var number = 1; number <= count; number++)
        {
            var folder = Path.Combine(interfaceFolder, $"{hubName}-port{number}");
            var id = $"{portPrefix}port{number}";
            var child = Path.Combine(hub, isRoot ? $"{busNumber}-{number}" : $"{hubName}.{number}");
            portIds[folder] = id;
            var peer = Path.Combine(folder, "peer");
            if (Directory.Exists(peer))
            {
                peers[id] = Resolve(peer);
            }
            // A device without its vendor id is one that left during the read.
            IReadOnlyList<UsbNode> occupant = Read(child, "idVendor") != null
                ? [Occupant(child, devicePrefix, chain + number, bus, portIds, peers, folders)]
                : [];
            yield return new UsbNode(id, UsbNodeKind.Port, $"Port {number}", occupant)
            {
                PortNumber = number,
                Bus = bus,
                UserConnectable = Read(folder, "connect_type") switch
                {
                    "hotplug" => true,
                    "hardwired" or "not used" => false,
                    _ => null,
                },
                // The kernel links a port to its Type-C connector where the firmware describes one; no link says nothing.
                UsbC = Directory.Exists(Path.Combine(folder, "connector")) ? true : null,
            };
        }
    }

    private static UsbNode Occupant(string path, string devicePrefix, string chain, UsbBus? bus,
        Dictionary<string, string> portIds, Dictionary<string, string> peers, Dictionary<string, string>? folders)
    {
        var id = $"usb-device-{devicePrefix}-{chain}";
        folders?.TryAdd(path, id);
        var isHub = Hex(path, "bDeviceClass") == HubClass;
        var reported = Read(path, "product");
        IReadOnlyList<UsbNode> children = isHub
            ? [.. Ports(path, id + "|", devicePrefix, chain + ".", bus, portIds, peers, folders)]
            : [];
        var node = new UsbNode(id, isHub ? UsbNodeKind.Hub : UsbNodeKind.Device, reported ?? (isHub ? "USB hub" : "Unknown USB device"), children)
        {
            VendorId = (ushort?)Hex(path, "idVendor"),
            ProductId = (ushort?)Hex(path, "idProduct"),
            LinkSpeed = Speed(path),
            DeviceKind = isHub ? null : UsbDeviceKinds.FromInterfaceClasses(InterfaceClasses(path)),
            HidOnly = isHub ? null : UsbDeviceKinds.HidOnly(InterfaceClasses(path)),
            Audio = isHub ? null : Audio(path),
        };
        return reported == null ? DeviceNames.FromList(node) : node;
    }

    private static List<int> InterfaceClasses(string device)
    {
        try
        {
            return [.. Directory.EnumerateDirectories(device, $"{Path.GetFileName(device)}:*")
                .Select(folder => Hex(folder, "bInterfaceClass")).OfType<int>()];
        }
        catch (DirectoryNotFoundException)
        {
            return []; // unplugged during the read
        }
    }

    // The kernel's "descriptors" file: the device descriptor, then each configuration's descriptors. The first is read,
    // as on Windows and macOS.
    private static AudioDirections? Audio(string device)
    {
        try
        {
            var bytes = File.ReadAllBytes(Path.Combine(device, "descriptors"));
            return bytes.Length > bytes.FirstOrDefault() ? UsbAudioDescriptors.Directions(bytes.AsSpan(bytes[0])) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    // The kernel's "speed" is in Mbit/s. 10000 and 20000 are one value, as Windows reports them (see UsbLinkSpeed).
    private static UsbLinkSpeed? Speed(string device) => Read(device, "speed") switch
    {
        "1.5" => UsbLinkSpeed.Low,
        "12" => UsbLinkSpeed.Full,
        "480" => UsbLinkSpeed.High,
        "5000" => UsbLinkSpeed.Super,
        "10000" or "20000" => UsbLinkSpeed.SuperPlus,
        _ => null,
    };

    private static UsbNode Companions(UsbNode node, IReadOnlyDictionary<string, string> companions) =>
        node with
        {
            CompanionPortId = companions.GetValueOrDefault(node.Id),
            Children = [.. node.Children.Select(child => Companions(child, companions))],
        };

    private static string Resolve(string link) =>
        new DirectoryInfo(link).ResolveLinkTarget(returnFinalTarget: true)?.FullName ?? Path.GetFullPath(link);

    // A missing or unreadable file, also one of a device unplugged during the read, is a value not reported.
    private static string? Read(string folder, string file)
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

    // Ids are four hex digits, classes two; PCI ids start with 0x.
    private static int? Hex(string folder, string file) =>
        Read(folder, file) is { } text
        && int.TryParse(text.StartsWith("0x", StringComparison.Ordinal) ? text[2..] : text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;
}
