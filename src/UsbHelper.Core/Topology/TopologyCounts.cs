using System.Globalization;
using UsbHelper.Core.Detection;

namespace UsbHelper.Core.Topology;

/// <summary>Where a hub or device sits in the tree.</summary>
/// <param name="Tier">USB tier: the computer's own port is on tier 1, each hub below it adds one, the node's own tier counts.</param>
/// <param name="HubsInFront">
/// The external hubs between the computer's own port and the node, and the hubs marked on that path (#307). Information
/// only: no limit is judged by it.
/// </param>
public sealed record ConnectionDepth(int Tier, int HubsInFront);

/// <summary>Hub count and deepest tier on one bus.</summary>
public sealed record BusCounts(int Hubs, int DeepestTier);

/// <summary>
/// The counts per bus (#195). A USB 3 hub is two hubs in one box, one on each bus, and each bus has its own tree and
/// limits, so the halves are not added up.
/// </summary>
/// <param name="BusUnknown">
/// True when a counted hub or device is on a port whose bus the operating system does not report. It is in neither
/// bus's numbers, so they are then minimums.
/// </param>
/// <param name="Usb4Routers">
/// The USB4 routers the controllers report (#332, #359): a USB4 dock is a router, not a hub, and its USB hubs count on
/// USB 2 and USB 3. Each controller reports the routers in the chain on its port, the deepest router's depth (one dock:
/// 1; a dock behind a dock: 2), as the rules count them on a path; this is the sum over the controllers. Docks that
/// branch from one router are not seen apart, so the number is then a minimum. Null when no controller measures them.
/// </param>
/// <param name="UnknownBusHubs">The hubs on ports whose bus is not reported, the hubs their marks add included.</param>
/// <param name="AnyBusKnown">True when at least one counted hub or device is on a port with a known bus.</param>
public sealed record PerBusCounts(BusCounts Usb2, BusCounts Usb3, int? Usb4Routers, int UnknownBusHubs, bool BusUnknown, bool AnyBusKnown)
{
    /// <summary>
    /// The hubs shown to the user (#298): the sum of the hubs on each bus, plus those on an unknown bus. A USB 3 hub
    /// counts once on USB 2 and once on USB 3, because the operating system reports each half as a hub.
    /// </summary>
    public int Hubs => Usb2.Hubs + Usb3.Hubs + UnknownBusHubs;

    /// <summary>
    /// "3 (2+1)": the hubs, then in brackets those on USB 2 and USB 3 (#298, #359); just "3" when no bus is known.
    /// Invariant, for the English log and exports; the app formats its own.
    /// </summary>
    public string HubsText => AnyBusKnown
        ? string.Create(CultureInfo.InvariantCulture, $"{Hubs} ({Usb2.Hubs}+{Usb3.Hubs})")
        : Hubs.ToString(CultureInfo.InvariantCulture);

    /// <summary>"USB4 routers: 1" when a controller reports a USB4 router (#359), else null. Invariant, as <see cref="HubsText"/>.</summary>
    public string? RoutersText => Usb4Routers is > 0 and var routers
        ? string.Create(CultureInfo.InvariantCulture, $"USB4 routers: {routers}")
        : null;
}

/// <summary>
/// The counting rules for the topology limits, hubs and tiers (owner decisions in #2, #39 and #297).
/// Example: laptop port, dock hub, monitor hub, keyboard: the keyboard is tier 4, and there are 2 hubs.
/// Counting starts at the computer's own (user-connectable) port: a hub reached from the root hub only through ports
/// that are not user-connectable is built into the computer and is not counted; it has no depth. Hubs inside docks
/// and monitors count like any other hub, because the operating system reports them as hubs. A hub on a port the
/// operating system says nothing about is counted (<see cref="PossiblyBuiltIn"/>).
/// A hub that could not be read (it has a <see cref="UsbNode.Problem"/> and no ports) counts as one hub with
/// nothing below it, so the counts are then minimums; the diagnostics must report that case as unknown.
/// Active cables and extenders the operating system does not show are marked by the user per port (#45, #307): a
/// <see cref="CableMark"/> adds its tiers to everything behind that port and its hubs on that port's bus. On a port whose
/// bus is not reported, those hubs count toward the total only, like the hubs on it. A mark on a port with nothing on
/// it adds nothing.
/// </summary>
public static class TopologyCounts
{
    /// <summary>
    /// Number of external hubs connected to the computer, the hubs added by the user's marks included: the sum over the
    /// buses (<see cref="PerBusCounts.Hubs"/>), so each half of a USB 3 hub counts. Root hubs and built-in hubs are not
    /// counted.
    /// </summary>
    /// <param name="marks">The user's marks per port id, for active cables and extenders the operating system does not show.</param>
    public static int HubCount(IReadOnlyList<UsbNode> tree, IReadOnlyDictionary<string, CableMark>? marks = null) =>
        PerBus(tree, marks).Hubs;

    /// <summary>
    /// Hubs and deepest tier per bus. A hub or device belongs to the bus of the port it is plugged into. One on a port
    /// with an unknown bus is left out of both and sets <see cref="PerBusCounts.BusUnknown"/>: never guessed.
    /// </summary>
    /// <param name="marks">The user's marks per port id, for active cables and extenders the operating system does not show.</param>
    /// <param name="onPorts">
    /// Only the hubs and devices plugged into these ports, for one of the computer's ports and what is behind it; null for
    /// all. The USB4 routers are then left out: a controller reports them, not a port.
    /// </param>
    public static PerBusCounts PerBus(IReadOnlyList<UsbNode> tree, IReadOnlyDictionary<string, CableMark>? marks = null,
        IReadOnlySet<string>? onPorts = null)
    {
        var entries = Counted(tree, marks).Where(entry => onPorts == null || onPorts.Contains(entry.Port.Id)).ToList();
        BusCounts On(UsbBus? bus)
        {
            var onBus = entries.Where(entry => entry.Bus == bus).ToList();
            return new BusCounts(
                onBus.Count(entry => entry.Node.Kind == UsbNodeKind.Hub) + MarkedHubs(entries, marks, port => port.Bus == bus),
                onBus.Select(entry => entry.Depth.Tier).DefaultIfEmpty(0).Max());
        }
        var routers = onPorts != null ? [] : tree.Where(node => node.Kind == UsbNodeKind.Controller && node.Usb4Routers != null).ToList();
        return new PerBusCounts(On(UsbBus.Usb2), On(UsbBus.Usb3), routers.Count == 0 ? null : routers.Sum(node => node.Usb4Routers!.Value), On(null).Hubs,
            entries.Any(entry => entry.Bus == null), entries.Any(entry => entry.Bus != null));
    }

    /// <summary>
    /// The bus of the port each counted hub and device is plugged into, by id; null when the operating system does not
    /// report it.
    /// </summary>
    public static IReadOnlyDictionary<string, UsbBus?> Buses(IReadOnlyList<UsbNode> tree) =>
        Counted(tree, null).ToDictionary(entry => entry.Node.Id, entry => entry.Bus);

    /// <summary>
    /// Tier of every connected hub and device, by id. Root hubs, built-in hubs and controllers are not included.
    /// </summary>
    /// <param name="marks">The user's marks per port id, for active cables and extenders the operating system does not show.</param>
    /// <param name="onPorts">Only the hubs and devices plugged into these ports, as in <see cref="PerBus"/>; null for all.</param>
    public static IReadOnlyDictionary<string, ConnectionDepth> Depths(IReadOnlyList<UsbNode> tree, IReadOnlyDictionary<string, CableMark>? marks = null,
        IReadOnlySet<string>? onPorts = null) =>
        Counted(tree, marks).Where(entry => onPorts == null || onPorts.Contains(entry.Port.Id)).ToDictionary(entry => entry.Node.Id, entry => entry.Depth);

    /// <summary>
    /// The path of every connected hub and device, by id (#326): the external hubs in front of it and the marks on the way.
    /// </summary>
    /// <param name="marks">The user's marks per port id, for active cables and extenders the operating system does not show.</param>
    public static IReadOnlyDictionary<string, DevicePath> Paths(IReadOnlyList<UsbNode> tree, IReadOnlyDictionary<string, CableMark>? marks = null) =>
        Counted(tree, marks).ToDictionary(entry => entry.Node.Id, entry => entry.Path);

    /// <summary>
    /// The connected USB devices (#307): every counted node that is not a hub, once, on whichever bus. Root hubs, hubs
    /// (both halves of a USB 3 hub), controllers and ports are not devices.
    /// </summary>
    public static int DeviceCount(IReadOnlyList<UsbNode> tree, IReadOnlySet<string>? onPorts = null) =>
        Counted(tree, null).Count(entry => entry.Node.Kind == UsbNodeKind.Device && (onPorts == null || onPorts.Contains(entry.Port.Id)));

    /// <summary>Every element of <paramref name="tree"/> for which <see cref="CannotBeRead"/> is true.</summary>
    public static IEnumerable<UsbNode> Unreadable(IReadOnlyList<UsbNode> tree) =>
        tree.SelectMany(node => Unreadable(node.Children).Prepend(node)).Where(CannotBeRead);

    /// <summary>
    /// True when what is behind <paramref name="node"/> could not be read: a hub without ports, a controller without a
    /// root hub, or a port with an error and nothing on it. What is behind it is unknown, so the counts are then
    /// minimums. A working hub always has at least one port, and a port with a connection error still shows the device
    /// that caused it. That device is unreadable too when it could not be identified (#185): no vendor and product id,
    /// and a problem or a placeholder id, so it may be a hub.
    /// </summary>
    public static bool CannotBeRead(UsbNode node) =>
        (node.Children.Count == 0
            && (node.Kind is UsbNodeKind.Hub or UsbNodeKind.Controller || (node.Kind == UsbNodeKind.Port && node.Problem != null)))
        || IsUnidentified(node);

    /// <summary>
    /// A device the operating system could not identify (#185): no vendor and product id, and a problem or a placeholder
    /// id (one with <c>|</c>, see <see cref="UsbNode.Id"/>). It may be a hub.
    /// </summary>
    public static bool IsUnidentified(UsbNode node) =>
        node.Kind == UsbNodeKind.Device && node.VendorId == null && node.ProductId == null
        && (node.Problem != null || node.Id.Contains('|', StringComparison.Ordinal));

    /// <summary>
    /// Hubs counted as external although the operating system does not say whether their port is built into the
    /// computer: hubs on a port of a root hub or built-in hub whose <see cref="UsbNode.UserConnectable"/> is null.
    /// </summary>
    public static IEnumerable<UsbNode> PossiblyBuiltIn(IReadOnlyList<UsbNode> tree) =>
        tree.SelectMany(controller => controller.Children).SelectMany(PossiblyBuiltInBelow);

    // The hubs added by the marks on the ports of the counted hubs and devices that match.
    private static int MarkedHubs(IEnumerable<(UsbNode Node, ConnectionDepth Depth, UsbBus? Bus, UsbNode Port, DevicePath Path)> entries,
        IReadOnlyDictionary<string, CableMark>? marks, Func<UsbNode, bool> match) =>
        marks == null ? 0
        : entries.Select(entry => entry.Port).DistinctBy(port => port.Id).Where(match).Sum(port => marks.GetValueOrDefault(port.Id)?.Hubs ?? 0);

    private static IEnumerable<(UsbNode Node, ConnectionDepth Depth, UsbBus? Bus, UsbNode Port, DevicePath Path)> Counted(IReadOnlyList<UsbNode> tree, IReadOnlyDictionary<string, CableMark>? marks) =>
        tree.SelectMany(controller => controller.Children.SelectMany(rootHub =>
            Below(rootHub, hubsAbove: 1, inFront: 0, builtIn: true, marks, new DevicePath([], [])
            {
                ComputerHubs = Hidden(controller),
                // A controller that reports its tier limit (macOS) has measured its own hubs, also none at limit 7 (#574).
                ComputerHubsMeasured = controller.TierLimit != null,
                Usb4Routers = controller.Usb4Routers,
                Usb4Link = controller.Usb4Link,
            })));

    // The hubs a controller does not show, from its tier limit (#330), as detected computer hubs in front of every port.
    private static IReadOnlyList<string> Hidden(UsbNode controller) =>
        [.. Enumerable.Repeat(string.Create(CultureInfo.InvariantCulture, $"{controller.Name} tier limit {controller.TierLimit}"), controller.HiddenHubs)];

    // hubsAbove counts the hub itself, every counted hub above it, root hub included, and every tier marked above it.
    // inFront counts the external hubs above the hub's ports, the hub itself included unless it is built in, and every
    // hub marked above them.
    // builtIn: the hub is the root hub or built into the computer, so its ports may be the computer's own.
    private static IEnumerable<(UsbNode Node, ConnectionDepth Depth, UsbBus? Bus, UsbNode Port, DevicePath Path)> Below(
        UsbNode hub, int hubsAbove, int inFront, bool builtIn, IReadOnlyDictionary<string, CableMark>? marks, DevicePath path)
    {
        foreach (var port in hub.Children)
        {
            var mark = marks?.GetValueOrDefault(port.Id);
            var above = hubsAbove + (mark?.Tiers ?? 0);
            var hubs = inFront + (mark?.Hubs ?? 0);
            var portPath = mark == null ? path : path with { Marks = [.. path.Marks, (PortName(hub, port), mark)] };
            foreach (var connected in port.Children)
            {
                // Inside the computer (#330): on a port that is not user-connectable, or a node Windows puts in the
                // computer's own container (InLocalMachineContainer). Outside: a node Windows puts in another container.
                // The container is the stronger evidence: it describes the device itself, not the port, so when the two
                // disagree (an internal port with a device outside the PC on it), the node counts as outside.
                var inside = builtIn && connected.InLocalMachine != false && (port.UserConnectable == false || connected.InLocalMachine == true);
                var outside = builtIn && connected.InLocalMachine == false;
                if (connected.Kind == UsbNodeKind.Hub && inside)
                {
                    // A hub built into the computer (#330): not an external hub, but a computer_hub for what is behind it.
                    foreach (var entry in Below(connected, above, hubs, builtIn: true, marks, portPath with { ComputerHubs = [.. portPath.ComputerHubs, connected.Name] }))
                    {
                        yield return entry;
                    }
                    continue;
                }
                // A node on an internal port (a built-in webcam) has no computer_hub in front of an external port: a
                // measured none (#399). A node outside the computer on its own port: the computer hubs in front of it
                // are known, possibly none.
                var measured = outside ? portPath with { ComputerHubsMeasured = true } : portPath;
                var nodePath = inside ? portPath with { ComputerHubs = [], ComputerHubsMeasured = true, BuiltIn = true } : measured;
                yield return (connected, new ConnectionDepth(Tier: above + 1, HubsInFront: hubs), port.Bus, port, nodePath);
                if (connected.Kind == UsbNodeKind.Hub)
                {
                    foreach (var entry in Below(connected, above + 1, hubs + 1, builtIn: false, marks, measured with { Hubs = [.. measured.Hubs, connected.Name] }))
                    {
                        yield return entry;
                    }
                }
            }
        }
    }

    // "Port 2 of HUB1", as the user sees the port the mark is on.
    private static string PortName(UsbNode hub, UsbNode port) => $"{port.Name} of {hub.Name}";

    // A hub in the computer's own container is built in, and one outside it is known to be external (#330), as Below
    // counts them; only a hub with neither reading on a port of unknown kind is possibly built in.
    private static IEnumerable<UsbNode> PossiblyBuiltInBelow(UsbNode builtInHub) =>
        builtInHub.Children.SelectMany(port => port.Children.Where(node => node.Kind == UsbNodeKind.Hub).SelectMany(hub =>
            hub.InLocalMachine == false ? []
            : port.UserConnectable == false || hub.InLocalMachine == true ? PossiblyBuiltInBelow(hub)
            : port.UserConnectable == null ? [hub]
            : []));
}
