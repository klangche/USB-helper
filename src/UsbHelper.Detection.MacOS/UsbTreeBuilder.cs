using UsbHelper.Core.Detection;

namespace UsbHelper.Detection.MacOS;

/// <summary>
/// Turns IORegistry entries into the operating-system-neutral tree. The registry parent of a device differs between
/// chip generations, so the place of a device comes only from its locationID: the top byte is the bus, then one
/// nibble per hub level holds the port number (0x01120000 is port 2 of the hub on port 1 of bus 1).
/// </summary>
internal static class UsbTreeBuilder
{
    private const int HubClass = 9;

    // #194: the bus of a port entry, read from the registry first: a root port's UsbTransportState names its transport in
    // its last path part, /USB2 or /USB3 (M4 capture, 2026-12-15). A port without it (a hub's) falls back to the USB
    // version in its class name (AppleUSB20HubPort, AppleT8103USB30XHCIPort, AppleUSB30XHCIARMPort), which also covers a
    // later chip's prefix. Any other port class (a USB40 one, say) has an unknown bus, never a guess.
    private static UsbBus? BusOf(RegistryEntry entry) =>
        entry.GetString("UsbTransportState") is { } state && state.EndsWith("/USB3", StringComparison.Ordinal) ? UsbBus.Usb3
        : entry.GetString("UsbTransportState") is { } other && other.EndsWith("/USB2", StringComparison.Ordinal) ? UsbBus.Usb2
        : PortClass.Match(entry.ClassName) is { Success: true } match ? (match.Groups[1].Value == "2" ? UsbBus.Usb2 : UsbBus.Usb3)
        : null;

    private static readonly System.Text.RegularExpressions.Regex PortClass = new(
        @"^Apple(?:T\d+)?USB([23])0(?:XHCI(?:ARM)?|Hub)Port$", System.Text.RegularExpressions.RegexOptions.Compiled | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>The node id of a hub or device by its locationID; the throughput reader names devices the same way (#586).</summary>
    internal static string DeviceId(long locationId) => $"usb-device-{locationId:x8}";

    private static string PathKey(IEnumerable<int> path) => string.Join('.', path);

    public static IReadOnlyList<UsbNode> Build(IReadOnlyList<RegistryEntry> controllers) =>
        controllers.Select(Controller).ToList();

    /// <summary>
    /// The tree with the USB4 routers of each bus on the controller of that bus's port (#332). On Apple silicon each USB-C
    /// port has its own controller, and a USB4 dock's USB stays on it (the owner's M1 Max probe on #267). The link is
    /// by number: <c>thunderboltusb4_bus_N</c> belongs to the controller whose locationID is N in its top byte
    /// (<c>@0N000000</c>). That mapping is seen on one port of one Mac so far; a controller with no bus of its number
    /// gets no reading, so its routers stay "not measured".
    /// </summary>
    public static IReadOnlyList<UsbNode> Build(IReadOnlyList<RegistryEntry> controllers, IReadOnlyList<ThunderboltBus>? buses,
        IReadOnlyList<ThunderboltPortLink>? links = null) =>
        [.. controllers.Select((controller, index) => (Node: Controller(controller, index), Location: controller.GetNumber("locationID")))
            .Select(each => each.Location is { } location && buses?.FirstOrDefault(bus => bus.Index == (int)((location >> 24) & 0xFF)) is { } bus
                ? each.Node with { Usb4Routers = bus.RouterDepth, Usb4Link = bus.Devices.Count > 0 ? $"{bus.Name}: {string.Join(", ", bus.Devices)}" : bus.Name,
                    Usb4Rate = MacThunderbolt.LinkRate(bus, links) }
                : each.Node)];

    /// <summary>Port numbers from the nibbles of a locationID, ending at the first zero nibble.</summary>
    internal static IReadOnlyList<int> PortPath(long locationId)
    {
        var path = new List<int>();
        for (var shift = 20; shift >= 0; shift -= 4)
        {
            var nibble = (int)((locationId >> shift) & 0xF);
            if (nibble == 0)
            {
                break;
            }

            path.Add(nibble);
        }

        return path;
    }

    private sealed record Placed(RegistryEntry Entry, long LocationId, IReadOnlyList<int> Path)
    {
        /// <summary>Ports the hub's own port entries list, so a hub with nothing connected still has its ports.</summary>
        public IReadOnlySet<int> HubPorts { get; } = PortsOf(Entry);
    }

    // A port entry says "PortNumber" on the host controller and "port" on a hub; both sit below the hub, not below the
    // devices on it. Its place on the hub is the last nibble of its own locationID, the same source devices are placed
    // by: on Apple silicon "PortNumber" is the USB-C receptacle, the same on its USB 2 and USB 3 entry (#187).
    private static long? PortNumberOf(RegistryEntry entry) =>
        (entry.GetNumber("port") ?? entry.GetNumber("PortNumber")) is { } number
            ? entry.GetNumber("locationID") is { } location && PortPath(location) is { Count: > 0 } path ? path[^1] : number
            : null;

    private static HashSet<int> PortsOf(RegistryEntry hub)
    {
        var numbers = new HashSet<int>();
        void Walk(RegistryEntry entry)
        {
            foreach (var child in entry.Children)
            {
                if (child.IsUsbDevice)
                {
                    continue;
                }

                if (PortNumberOf(child) is { } number and > 0)
                {
                    numbers.Add((int)number);
                }

                Walk(child);
            }
        }

        Walk(hub);
        return numbers;
    }

    private static UsbNode Controller(RegistryEntry controller, int index)
    {
        var location = controller.GetNumber("locationID");
        var id = location is { } loc ? $"usb-controller-{loc:x8}" : $"usb-controller-unknown{index}";

        var devices = new List<Placed>();
        var hubPorts = new List<IReadOnlyList<int>>();
        var portNumbers = new SortedSet<int>();
        var unplaced = 0;
        var buses = new Dictionary<string, UsbBus?>();
        var faults = new Dictionary<string, FaultReason>();
        Collect(controller.Children, devices, hubPorts, portNumbers, buses, faults, ref unplaced);

        foreach (var device in devices)
        {
            portNumbers.Add(device.Path[0]);
        }

        var rootHubId = id + "|roothub";
        var usbC = UsbCPorts(controller.Children);
        var ports = portNumbers.Select(number => Port(rootHubId, [], number, devices, hubPorts, buses, faults))
            .Select(port => usbC.Contains(port.PortNumber ?? 0) ? port with { UsbC = true } : port).ToList();
        // #358: a dual-role controller's one USB 2 and one USB 3 root port are the two halves of one USB-C connector.
        if (ports is [var first, var second] && first.UsbC == true && second.UsbC == true
            && new[] { first.Bus, second.Bus }.Order().SequenceEqual(new UsbBus?[] { UsbBus.Usb2, UsbBus.Usb3 }))
        {
            ports = [first with { CompanionPortId = second.Id }, second with { CompanionPortId = first.Id }];
        }
        var tierLimit = controller.GetNumber("UsbHostControllerTierLimit") is { } limit and > 0 and < 128 ? (int)limit : (int?)null;
        // #359: an Apple silicon controller (AppleT…USBXHCI, with its tier limit) drives the Mac's own receptacles, so its
        // root ports are the computer's own ports. Other controllers (Intel Macs, unknown classes) stay unknown.
        if (tierLimit != null && controller.ClassName.StartsWith("AppleT", StringComparison.Ordinal)
            && controller.ClassName.EndsWith("USBXHCI", StringComparison.Ordinal))
        {
            ports = [.. ports.Select(port => port.UserConnectable == null ? port with { UserConnectable = true } : port)];
        }
        var problem = controller.Error != null ? $"Could not read the controller: {controller.Error}"
            : unplaced > 0 ? $"{unplaced} USB device(s) could not be placed because they report no location."
            : null;
        var node = new UsbNode(id, UsbNodeKind.Controller, controller.Name, [new UsbNode(rootHubId, UsbNodeKind.Hub, "USB root hub", ports)])
        {
            Problem = problem,
            TierLimit = tierLimit,
        };
        // #645: an Intel Mac's controller is named from the PCI list by its PCI device's ids, as on Windows.
        return DeviceNames.FromPciList(node, PciId(controller.GetNumber("vendor-id")), PciId(controller.GetNumber("device-id")));
    }

    // A PCI id is 16 bits; the registry gives it as 4 bytes of data.
    private static int? PciId(long? value) => value is >= 0 and <= 0xFFFF ? (int)value : null;

    // #268: the root ports of a dual-role controller, named usb-drd<N>-port-hs/ss, are USB-C. On the owner's M1 Max the
    // three usb-drd controllers are the three USB-C receptacles system_profiler lists (#267), and only a USB-C port can
    // swap roles. Other port names (a Mac mini's USB-A ports) stay unknown, never a guess.
    private static HashSet<int> UsbCPorts(IReadOnlyList<RegistryEntry> rootEntries) =>
        [.. rootEntries.Where(entry => !entry.IsUsbDevice && entry.Name.StartsWith("usb-drd", StringComparison.Ordinal))
            .Select(entry => PortNumberOf(entry) is { } number and > 0 ? (int)number
                : entry.GetNumber("locationID") is { } location && PortPath(location) is [var fromLocation] ? fromLocation : 0)
            .Where(number => number > 0)];

    private static void Collect(
        IReadOnlyList<RegistryEntry> entries, List<Placed> devices, List<IReadOnlyList<int>> hubPorts, SortedSet<int> portNumbers,
        Dictionary<string, UsbBus?> buses, Dictionary<string, FaultReason> faults, ref int unplaced)
    {
        foreach (var entry in entries)
        {
            // A port entry's place is its locationID path; two entries on one place with different buses leave it unknown.
            if (!entry.IsUsbDevice && entry.GetNumber("locationID") is { } entryLocation && PortPath(entryLocation) is { Count: > 0 } entryPath
                && BusOf(entry) is { } bus)
            {
                var key = PathKey(entryPath);
                buses[key] = buses.TryGetValue(key, out var known) && known != bus ? null : bus;
            }

            if (entry.IsUsbDevice)
            {
                var location = entry.GetNumber("locationID");
                var path = location is { } l ? PortPath(l) : [];
                if (path.Count > 0)
                {
                    devices.Add(new Placed(entry, location!.Value, path));
                }
                else if (location == null)
                {
                    unplaced++;
                }
                // A device with a location but no port is the controller's root hub entry: its children are collected below.
            }
            else if (entry.ClassName.EndsWith("HubPort", StringComparison.Ordinal) && entry.GetNumber("locationID") is { } portLocation)
            {
                // A hub port exists whether or not something is plugged in; without it an unplugged device has no port to show.
                var portPath = PortPath(portLocation);
                hubPorts.Add(portPath);
                if (PortFault(entry.GetNumber("port-status"), entry.GetNumber("kPortStatOverCurrentCount"), entry.GetNumber("kPortStatEnumerationFailureCount")) is { } fault)
                {
                    faults[PathKey(portPath)] = fault;
                }
            }
            else if (PortNumberOf(entry) is { } number and > 0)
            {
                portNumbers.Add((int)number);
            }

            // Ports below a hub on a port belong to that hub, not to the root hub.
            var below = entry.IsUsbDevice && entry.GetNumber("locationID") is { } at && PortPath(at).Count > 0 ? new SortedSet<int>() : portNumbers;
            Collect(entry.Children, devices, hubPorts, below, buses, faults, ref unplaced);
        }
    }

    private static UsbNode Port(
        string hubId, IReadOnlyList<int> hubPath, int number, List<Placed> devices, List<IReadOnlyList<int>> hubPorts,
        Dictionary<string, UsbBus?> buses, Dictionary<string, FaultReason> faults)
    {
        var id = $"{hubId}|port{number}";
        var path = hubPath.Append(number).ToList();
        var occupant = devices.FirstOrDefault(d => d.Path.SequenceEqual(path));
        return new UsbNode(id, UsbNodeKind.Port, $"Port {number}", occupant == null ? [] : [Occupant(occupant, devices, hubPorts, buses, faults)])
        {
            PortNumber = number,
            Bus = buses.GetValueOrDefault(PathKey(path)),
            // #596: a reason only for a port whose device fails now (see PortFault), never for an empty or working port.
            FaultReason = occupant == null && faults.TryGetValue(PathKey(path), out var reason) ? reason : null,
            Problem = occupant == null && faults.TryGetValue(PathKey(path), out var shown) ? FaultReasons.Text(shown) : null,
        };
    }

    /// <summary>
    /// #596: the reason a hub port's device fails right now, or null. The port reports a connection (bit 0 of its
    /// "port-status") yet no device is in the registry for it, and its own counters say why: an over-current event, else a
    /// failed enumeration. The counters count since start, so they are read only for a port that fails now; Windows reports
    /// the same two reasons from the port's present state, so one device gives one reason on both systems.
    /// </summary>
    internal static FaultReason? PortFault(long? status, long? overCurrentCount, long? enumerationFailureCount) =>
        status is not { } bits || (bits & 1) == 0 ? null
        : overCurrentCount > 0 ? FaultReason.Overcurrent
        : enumerationFailureCount > 0 ? FaultReason.NotRecognized
        : null;

    private static UsbNode Occupant(Placed placed, List<Placed> devices, List<IReadOnlyList<int>> hubPorts, Dictionary<string, UsbBus?> buses, Dictionary<string, FaultReason> faults)
    {
        var entry = placed.Entry;
        var id = DeviceId(placed.LocationId);
        var isHub = entry.GetNumber("bDeviceClass") == HubClass;
        var vendor = entry.GetNumber("idVendor");
        var product = entry.GetNumber("idProduct");
        var reported = entry.GetString("USB Product Name") ?? entry.GetString("kUSBProductString");
        var name = reported ?? (isHub ? "USB hub" : "Unknown USB device");

        IReadOnlyList<UsbNode> children = [];
        if (isHub)
        {
            var below = devices.Select(d => d.Path).Concat(hubPorts)
                .Where(path => path.Count == placed.Path.Count + 1 && path.Take(placed.Path.Count).SequenceEqual(placed.Path));
            children = below.Select(path => path[^1]).Concat(placed.HubPorts).Distinct().Order()
                .Select(number => Port(id, placed.Path, number, devices, hubPorts, buses, faults)).ToList();
        }

        var node = new UsbNode(id, isHub ? UsbNodeKind.Hub : UsbNodeKind.Device, name, children)
        {
            VendorId = vendor is >= 0 and <= ushort.MaxValue ? (ushort)vendor : null,
            ProductId = product is >= 0 and <= ushort.MaxValue ? (ushort)product : null,
            LinkSpeed = LinkSpeed(entry.GetNumber("Device Speed")),
            Problem = entry.Error == null ? null : $"Could not read the device: {entry.Error}",
            DeviceKind = isHub ? null : UsbDeviceKinds.FromInterfaceClasses(InterfaceClasses(entry)),
            HidOnly = isHub ? null : UsbDeviceKinds.HidOnly(InterfaceClasses(entry)),
            Audio = !isHub && entry.Properties.GetValueOrDefault(RegistryEntry.ConfigurationKey) is byte[] configuration
                ? UsbAudioDescriptors.Directions(configuration) : null,
        };
        // #591: no product name of its own: named from the public USB ID list, as on Windows.
        return reported == null ? DeviceNames.FromList(node) : node;
    }

    // #524: kUSBDevicePropertySpeed ("Device Speed"): 0 low, 1 full, 2 high, 3 SuperSpeed, 4 SuperSpeed+ 10 Gbps,
    // 5 SuperSpeed+ 20 Gbps. 10 and 20 Gbps are one value, as Windows reports them (see UsbLinkSpeed).
    internal static UsbLinkSpeed? LinkSpeed(long? speed) => speed switch
    {
        0 => UsbLinkSpeed.Low,
        1 => UsbLinkSpeed.Full,
        2 => UsbLinkSpeed.High,
        3 => UsbLinkSpeed.Super,
        4 or 5 => UsbLinkSpeed.SuperPlus,
        _ => null,
    };

    // #274: the bInterfaceClass of the device's own IOUSBHostInterface entries, its direct children.
    private static List<int> InterfaceClasses(RegistryEntry device) =>
        device.Children.Where(child => child.ClassName == "IOUSBHostInterface")
            .Select(child => child.GetNumber("bInterfaceClass")).OfType<long>().Select(value => (int)value).ToList();
}
