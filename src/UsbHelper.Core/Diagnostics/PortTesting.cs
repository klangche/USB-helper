using System.Globalization;
using UsbHelper.Core.Database;
using UsbHelper.Core.Detection;

namespace UsbHelper.Core.Diagnostics;

/// <summary>One of the computer's own ports (#342): a user-connectable port on a root hub or a built-in hub.</summary>
/// <param name="Name">"Port 2", as the tree shows it; "Port 2 on Root hub 2" when another of the computer's ports has the same name.</param>
/// <param name="Bus">USB 2 or USB 3, as the operating system reports it; null when it does not.</param>
/// <param name="UsbC">True for a USB-C port, false for another kind, null when the operating system does not say.</param>
/// <param name="Order">Its place in the tree, for sorting.</param>
public sealed record ComputerPort(string Id, string Name, UsbBus? Bus, bool? UsbC = null, int Order = 0)
{
    /// <summary>"Port 1 (USB-C, USB 3)", "Port 1 (USB 3)", or "Port 1" when neither is known.</summary>
    public string Label => Details(UsbC == true ? "USB-C" : null, Bus switch { UsbBus.Usb2 => "USB 2", UsbBus.Usb3 => "USB 3", _ => null }) is { } details
        ? $"{Name} ({details})"
        : Name;

    /// <summary>The known details joined with ", ", or null when there are none.</summary>
    public static string? Details(params string?[] details) =>
        details.OfType<string>().ToList() is { Count: > 0 } known ? string.Join(", ", known) : null;
}

/// <summary>
/// The same setup moved to another of the computer's ports (#342): everything behind <see cref="From"/> went away and
/// hubs and devices with the same vendor and product ids came behind <see cref="To"/>, in the same change or a later one.
/// </summary>
/// <param name="Pairs">Each node that came back: its id behind the old port and behind the new one.</param>
/// <param name="NotBack">The nodes that did not come back; they stay missing.</param>
public sealed record SetupMove(ComputerPort From, ComputerPort To, IReadOnlyList<(string Before, string After)> Pairs, IReadOnlyList<UsbNode> NotBack);

/// <summary>One device behind a port when it was last evaluated (#342).</summary>
/// <param name="Bus">The bus it ran on, or null when unknown.</param>
/// <param name="Error">True when the operating system reported a problem with it, or it was disconnected.</param>
public sealed record PortDevice(string Name, UsbBus? Bus, bool Error);

/// <summary>The last result of the setup on one of the computer's ports (#342).</summary>
/// <param name="Devices">Each device behind it (not the hubs), by vendor and product id.</param>
public sealed record PortResult(ComputerPort Port, ConnectionStatus Status, IReadOnlyDictionary<string, PortDevice> Devices);

/// <summary>How a port was worse than another with the same setup (#342).</summary>
public enum PortDifferenceKind
{
    /// <summary>A device had an error on the worse port and none on the better one.</summary>
    Error,

    /// <summary>A device ran on USB 2 on the worse port and on USB 3 on the better one.</summary>
    Usb2,

    /// <summary>The setup was within the limits on the better port and over one on the worse port.</summary>
    Limit,
}

/// <summary>A difference between two ports that had the same setup (#342).</summary>
/// <param name="Device">The device, or null for <see cref="PortDifferenceKind.Limit"/>, which is about the whole setup.</param>
/// <param name="Status">For <see cref="PortDifferenceKind.Limit"/>, the result on <see cref="Worse"/>.</param>
public sealed record PortDifference(PortDifferenceKind Kind, string? Device, ComputerPort Worse, ComputerPort Better, ConnectionStatus Status = ConnectionStatus.Green);

/// <summary>"Ports tested" (#342): each port tried with its result, and the ports not tried.</summary>
/// <param name="Total">
/// The computer's ports: its computer file's USB <c>ports</c> entries (ASUS ROG Strix G713RW: 3), unless the system showed more
/// ports than the file has entries, which means an entry stands for several ports (MacBook Pro: one <c>thunderbolt4</c>
/// for three); then, and without a file, the ports seen this session.
/// </param>
/// <param name="SeenOnly">
/// No total (#399): some ports, and what is on them, do not say whether they are the user's (Intel Macs, some Windows
/// computers), so <see cref="Total"/> is not shown.
/// </param>
public sealed record PortsTested(IReadOnlyList<PortResult> Tried, IReadOnlyList<ComputerPort> NotTried, int Total, bool SeenOnly);

/// <summary>
/// Testing a setup on several of the computer's ports (#342). It recognises the same setup moved to another port by
/// vendor and product ids and the shape of the tree, never by serial numbers; keeps the last result per port; and says
/// how the ports differ. Session only: nothing is saved.
/// </summary>
public sealed class PortTesting
{
    private readonly Dictionary<string, PortResult> results = [];
    private readonly Dictionary<string, ComputerPort> seen = [];

    // The two halves of each connector seen this session (#342), by port id both ways.
    private readonly Dictionary<string, string> pairs = [];

    // What left each computer port this session, and whether the port emptied since (#358).
    private readonly Dictionary<string, Departed> departed = [];

    // What arrived on a port and stood in for a departed hub or device, so it cannot stand in for a second one.
    private readonly HashSet<string> claimed = [];

    // What left a computer port and has not come back: whether the port then emptied, and, once the setup was found
    // again, the port it is on now; what is left is claimed when it shows up there.
    private sealed record Departed(ComputerPort Port, List<UsbNode> Nodes, bool Emptied, string? MovedTo = null);

    /// <summary>The other half of <paramref name="portId"/>'s connector, as learned this session (#266), or null.</summary>
    public string? PartnerOf(string portId) => pairs.GetValueOrDefault(portId);

    /// <summary>The two halves of each connector seen this session, by port id both ways (#370: the tree by port uses them).</summary>
    public IReadOnlyDictionary<string, string> Pairs => pairs;

    /// <summary>The computer's own ports in <paramref name="tree"/>, in tree order: user-connectable, or not said, on a root hub or a built-in hub.</summary>
    public static IReadOnlyList<ComputerPort> PortsOf(IReadOnlyList<UsbNode> tree) => [.. Ports(tree).Select(each => each.Port)];

    /// <summary>
    /// Notes the change from <paramref name="before"/> to <paramref name="after"/> and returns the move or replug it
    /// completes, if any (#342, #358). What leaves a computer port is remembered for the session, with whether the port
    /// then emptied. Hubs and devices that arrive on a port are the same setup when every one of them, by vendor and
    /// product id, left a port that emptied: that port itself first (a replug, <see cref="SetupMove.From"/> equal to
    /// <see cref="SetupMove.To"/>), else another (a move). The halves of one USB-C port, and an unplug and a plug-in,
    /// arrive as separate changes, so what has not come back yet stays waiting for the next change. A single device that
    /// drops while the rest of its port stays connected is not a replug: it stays "reconnected" (#54). Null when nothing
    /// came back.
    /// </summary>
    public SetupMove? Note(IReadOnlyList<UsbNode> before, IReadOnlyList<UsbNode> after)
    {
        Learn(Ports(before, pairs));
        Learn(Ports(after, pairs));
        var portsBefore = Occupied(before, pairs);
        var portsAfter = Occupied(after, pairs);
        foreach (var (id, (port, nodes)) in portsBefore)
        {
            var now = portsAfter.TryGetValue(id, out var still) ? still.Nodes.Select(node => node.Id).ToHashSet() : [];
            var left = nodes.Where(node => !now.Contains(node.Id)).ToList();
            if (left.Count > 0)
            {
                var known = departed.GetValueOrDefault(id) ?? new Departed(port, [], false);
                departed[id] = known with
                {
                    Nodes = [.. known.Nodes.Concat(left).DistinctBy(node => node.Id)],
                    Emptied = known.Emptied || !portsAfter.ContainsKey(id),
                };
            }
            if (!portsAfter.ContainsKey(id))
            {
                // An emptied port: whatever comes back there counts anew, also what left it earlier.
                claimed.ExceptWith(nodes.Concat(departed.GetValueOrDefault(id)?.Nodes ?? []).Select(node => node.Id));
            }
        }
        SetupMove? move = null;
        foreach (var (id, (to, nodes)) in portsAfter)
        {
            var was = portsBefore.TryGetValue(id, out var earlier) ? earlier.Nodes.Select(node => node.Id).ToHashSet() : [];
            var arrived = nodes.Where(node => !was.Contains(node.Id)).ToList();
            if (arrived.Count == 0)
            {
                continue;
            }
            var unclaimed = arrived.Where(node => !claimed.Contains(node.Id)).ToList();
            SetupMove? found = null;
            var sources = departed.Where(each => each.Value.Emptied && unclaimed.Count > 0).OrderBy(each => each.Key == id ? 0 : 1).ToList();
            // A source that explains everything that arrived comes before one that only came back among extras.
            foreach (var extras in new[] { false, true })
            {
                foreach (var (sourceId, source) in sources)
                {
                    if (found != null || Take(source.Nodes, unclaimed, extras) is not { } matched)
                    {
                        continue;
                    }
                    claimed.UnionWith(matched.Select(pair => pair.After));
                    departed[sourceId] = source with { MovedTo = to.Id };
                    // What an earlier move left behind follows the setup.
                    foreach (var (otherId, other) in departed.Where(each => each.Value.MovedTo == sourceId).ToList())
                    {
                        departed[otherId] = other with { MovedTo = to.Id };
                    }
                    found = new SetupMove(source.Port, to, matched, [.. source.Nodes]);
                }
            }
            if (found == null && departed.TryGetValue(id, out var gone) && gone.MovedTo == null)
            {
                if (gone.Emptied)
                {
                    // Something else on a port that had emptied: what left it is not looked for any more.
                    departed.Remove(id);
                }
                else
                {
                    // Back on a port that stayed connected (#54, "reconnected"): no longer waiting.
                    Forget(gone.Nodes, arrived);
                }
            }
            if (found != null)
            {
                // Two setups that moved in one change: both are applied, named after the first.
                move = move == null ? found : move with { Pairs = [.. move.Pairs, .. found.Pairs], NotBack = [.. move.NotBack, .. found.NotBack] };
            }
        }
        // What was left behind has moved too once it shows up where the setup is now, in whatever order it gets there.
        foreach (var (sourceId, source) in departed.Where(each => each.Value.MovedTo != null).ToList())
        {
            if (portsAfter.TryGetValue(source.MovedTo!, out var target))
            {
                foreach (var node in target.Nodes.Where(node => !claimed.Contains(node.Id)).ToList())
                {
                    if (Key(node) is { } key && source.Nodes.FirstOrDefault(old => Key(old) == key) is { } old)
                    {
                        source.Nodes.Remove(old);
                        claimed.Add(node.Id);
                        move = move == null
                            ? new SetupMove(source.Port, target.Port, [(old.Id, node.Id)], [.. source.Nodes])
                            : move with { Pairs = [.. move.Pairs, (old.Id, node.Id)], NotBack = [.. move.NotBack.Where(each => each.Id != old.Id)] };
                    }
                }
            }
        }
        foreach (var sourceId in departed.Where(each => each.Value.Nodes.Count == 0).Select(each => each.Key).ToList())
        {
            departed.Remove(sourceId);
        }
        return move;
    }

    // Takes one waiting node of the same vendor and product id for each arrived node that has one.
    private static void Forget(List<UsbNode> waiting, IReadOnlyList<UsbNode> arrived)
    {
        foreach (var node in arrived)
        {
            if (Key(node) is { } key && waiting.FirstOrDefault(old => Key(old) == key) is { } match)
            {
                waiting.Remove(match);
            }
        }
    }

    // Pairs arrived nodes with waiting ones of the same vendor and product id, and takes those from the waiting list;
    // null, and nothing taken, unless every arrived node has a match or, with extras, every waiting one came back.
    private static List<(string Before, string After)>? Take(List<UsbNode> waiting, IReadOnlyList<UsbNode> arrived, bool extras)
    {
        var left = waiting.ToList();
        var pairs = new List<(string, string)>();
        foreach (var node in arrived)
        {
            var match = Key(node) is { } key ? left.FirstOrDefault(old => Key(old) == key) : null;
            if (match == null)
            {
                continue;
            }
            left.Remove(match);
            pairs.Add((match.Id, node.Id));
        }
        if (pairs.Count == 0 || (pairs.Count < arrived.Count && (!extras || left.Count > 0)))
        {
            return null;
        }
        waiting.Clear();
        waiting.AddRange(left);
        return pairs;
    }

    /// <summary>Remembers the result on every computer port that has a setup now (call after each evaluation).</summary>
    public void Update(IReadOnlyList<UsbNode> tree, IReadOnlyDictionary<string, ConnectionStatus> connections)
    {
        var ports = Ports(tree, pairs);
        Learn(ports);
        var occupied = Occupied(tree, pairs);
        foreach (var (port, halves) in ports)
        {
            var unknown = halves.All(half => Connectable(half) == null);
            SeenPortsUnknown |= unknown;
            // An empty port the system says nothing about may be built in (#399): it is not counted as one of the computer's.
            if (!unknown || occupied.ContainsKey(port.Id))
            {
                seen[port.Id] = port;
            }
        }
        var buses = Topology.TopologyCounts.Buses(tree);
        foreach (var (port, nodes) in occupied.Values)
        {
            results[port.Id] = new PortResult(port,
                nodes.Select(node => connections.GetValueOrDefault(node.Id, ConnectionStatus.Grey)).Max(),
                nodes.Where(node => node.Kind == UsbNodeKind.Device && Key(node) != null).GroupBy(node => Key(node)!)
                    .ToDictionary(group => group.Key, group => new PortDevice(group.First().Name, buses.GetValueOrDefault(group.First().Id),
                        group.First().Problem != null || connections.GetValueOrDefault(group.First().Id) == ConnectionStatus.Red)));
        }
    }

    // Remembers each connector's halves, and drops what was kept under the other half's id while it looked like a port
    // of its own: it is the same connector.
    private void Learn(List<(ComputerPort Port, IReadOnlyList<UsbNode> Halves)> ports)
    {
        foreach (var (port, halves) in ports.Where(each => each.Halves.Count == 2))
        {
            var other = halves[1].Id;
            pairs[port.Id] = other;
            pairs[other] = port.Id;
            seen.Remove(other);
            results.Remove(other);
            departed.Remove(other);
        }
    }

    /// <summary>Forgets every port (Clear).</summary>
    public void Reset()
    {
        pairs.Clear();
        results.Clear();
        seen.Clear();
        departed.Clear();
        claimed.Clear();
        SeenPortsUnknown = false;
    }

    /// <summary>The ports tried with their last result, in tree order.</summary>
    public IReadOnlyList<PortResult> Tried => [.. results.Values.OrderBy(result => result.Port.Order)];

    /// <summary>
    /// How the ports tried differ, for every pair where one is worse: a device that connected on one and not on the
    /// other, that had an error on one only, or that ran on USB 3 on one and on USB 2 on the other; or the setup within
    /// the limits on one and over one on the other. Each difference names both ports.
    /// </summary>
    public IReadOnlyList<PortDifference> Differences()
    {
        var differences = new List<PortDifference>();
        var tried = Tried;
        foreach (var better in tried)
        {
            // Like with like (#358): only ports where the same devices were connected, so a device that was not plugged in
            // on one port is no difference, and a limit is compared only for the same setup.
            foreach (var worse in tried.Where(other => other != better && SameSetup(other, better)))
            {
                var found = differences.Count;
                foreach (var (key, device) in better.Devices)
                {
                    var there = worse.Devices[key];
                    if (there.Error && !device.Error)
                    {
                        differences.Add(new PortDifference(PortDifferenceKind.Error, device.Name, worse.Port, better.Port));
                    }
                    else if (device.Bus == UsbBus.Usb3 && there.Bus == UsbBus.Usb2)
                    {
                        differences.Add(new PortDifference(PortDifferenceKind.Usb2, device.Name, worse.Port, better.Port));
                    }
                }
                // Over a limit only when no device explains the worse result: an error or USB 2 also lowers it.
                if (differences.Count == found && better.Status == ConnectionStatus.Green && worse.Status is ConnectionStatus.Orange or ConnectionStatus.Purple)
                {
                    differences.Add(new PortDifference(PortDifferenceKind.Limit, null, worse.Port, better.Port, worse.Status));
                }
            }
        }
        // Once each (#358): a port worse for one reason is said once, against the first better port in tree order.
        return [.. differences.GroupBy(difference => (difference.Kind, difference.Device, difference.Worse.Id)).Select(group => group.First())];
    }

    private static bool SameSetup(PortResult a, PortResult b) => a.Devices.Keys.ToHashSet().SetEquals(b.Devices.Keys);

    /// <summary>The "Ports tested" summary; the total comes from <paramref name="profile"/>'s <c>ports</c> when it can (see <see cref="PortsTested.Total"/>).</summary>
    public PortsTested Summary(ResolvedProfile? profile = null)
    {
        var inFile = profile?.Find("ports")?.Fields.Values.Count(entry => entry.Fields.ContainsKey("usb")) ?? 0;
        var seenCount = Math.Max(seen.Count, results.Count);
        var fromFile = inFile > 0 && inFile >= seenCount;
        return new PortsTested(Tried, [.. seen.Values.Where(port => !results.ContainsKey(port.Id)).OrderBy(port => port.Order)],
            fromFile ? inFile : seenCount, !fromFile && SeenPortsUnknown);
    }

    /// <summary>True when any port seen does not say whether it is user-connectable, nor does what is on it.</summary>
    public bool SeenPortsUnknown { get; private set; }

    /// <summary>The summary as the log, the exported log and the report write it, in English.</summary>
    public static string LogText(PortsTested tested, IReadOnlyList<PortDifference> differences)
    {
        if (tested.Tried.Count == 0)
        {
            return "Ports tested: none.";
        }
        var stable = tested.Tried.All(result => result.Status == ConnectionStatus.Green);
        // Without a total (#399): the system does not say which empty ports are the computer's.
        var count = tested.SeenOnly
            ? string.Create(CultureInfo.InvariantCulture, $"{tested.Tried.Count} {(tested.Tried.Count == 1 ? "port" : "ports")}")
            : string.Create(CultureInfo.InvariantCulture, $"{tested.Tried.Count} of {tested.Total} ports");
        var text = stable
            ? $"Tested on {count}, all within limits."
            : $"Tested on {count}: "
              + string.Join(", ", tested.Tried.Select(result => $"{result.Port.Name} {Word(result.Status, result.Devices.Values.Any(device => device.Error))}{Reason(result, differences)}")) + ".";
        foreach (var port in tested.NotTried)
        {
            text += $" {port.Name} not tested.";
        }
        if (tested.SeenOnly)
        {
            text += " The system does not say how many ports this computer has.";
        }
        return text;
    }

    /// <summary>A difference as a finding's text, in English: "On Port 2 the Camera runs on USB 2 (USB 3 on Port 1)."</summary>
    public static string DifferenceText(PortDifference difference) => difference.Kind switch
    {
        PortDifferenceKind.Error => $"On {difference.Worse.Name} the {difference.Device} has an error; on {difference.Better.Name} it has none.",
        PortDifferenceKind.Usb2 => $"On {difference.Worse.Name} the {difference.Device} runs on USB 2 (USB 3 on {difference.Better.Name}).",
        _ => $"On {difference.Worse.Name} the setup is over a limit ({Word(difference.Status)}); on {difference.Better.Name} it is within.",
    };

    // The owner's words (#543), in English for the log.
    private static string Word(ConnectionStatus status, bool fault = false) => StatusLabels.Of(status, fault) switch
    {
        StatusLabel.WithinLimits => "within limits",
        StatusLabel.AboveRecommendation => "above recommendation",
        StatusLabel.ExceedsLimit => "exceeds limit",
        StatusLabel.FaultObserved => "fault observed",
        StatusLabel.Missing => "missing",
        _ => "not enough evidence",
    };

    // "(camera on USB 2)", "(camera did not connect)" or "(camera has an error)": the first device difference that makes
    // this port the worse one; a limit difference adds nothing, the status word already says it.
    private static string Reason(PortResult result, IReadOnlyList<PortDifference> differences) =>
        differences.FirstOrDefault(difference => difference.Worse.Id == result.Port.Id && difference.Kind != PortDifferenceKind.Limit) is { } worse
            ? worse.Kind switch
            {
                PortDifferenceKind.Error => $" ({worse.Device} has an error)",
                _ => $" ({worse.Device} on USB 2)",
            }
            : "";

    // The hubs and devices behind each occupied computer port, top first, in tree order, by port id. A connector with
    // two halves (#342) gives its USB 3 half's nodes first, then its USB 2 half's.
    private static Dictionary<string, (ComputerPort Port, IReadOnlyList<UsbNode> Nodes)> Occupied(IReadOnlyList<UsbNode> tree,
        IReadOnlyDictionary<string, string>? known = null)
    {
        var occupied = new Dictionary<string, (ComputerPort, IReadOnlyList<UsbNode>)>();
        foreach (var (port, halves) in Ports(tree, known))
        {
            var nodes = halves.SelectMany(half => half.Children).SelectMany(Flatten).ToList();
            if (nodes.Count > 0)
            {
                occupied[port.Id] = (port, nodes);
            }
        }
        return occupied;
    }

    // The computer's ports in tree order, each with its port nodes: one, or the two halves of one connector. A name that
    // two ports share gets the hub it is on.
    internal static List<(ComputerPort Port, IReadOnlyList<UsbNode> Halves)> Ports(IReadOnlyList<UsbNode> tree,
        IReadOnlyDictionary<string, string>? known = null)
    {
        var found = Connectors(tree.SelectMany(controller => controller.Children).SelectMany(rootHub => OwnPortNodes(rootHub)).ToList(), known);
        var shared = found.GroupBy(each => each.Halves[0].Name).Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet();
        var names = found.Select(each => shared.Contains(each.Halves[0].Name) ? $"{each.Halves[0].Name} on {each.Hub.Name}" : each.Halves[0].Name).ToList();
        // Still the same (two hubs of one name): numbered in tree order.
        var still = names.GroupBy(name => name).Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet();
        var numbered = new Dictionary<string, int>();
        var usbCPorts = 0;
        return [.. found.Select((each, i) =>
        {
            var name = names[i];
            if (still.Contains(name))
            {
                numbered[name] = numbered.GetValueOrDefault(name) + 1;
                name = string.Create(CultureInfo.InvariantCulture, $"{name} ({numbered[name]})");
            }
            var main = each.Halves[0];
            var bus = each.Halves.Any(half => half.Bus == UsbBus.Usb3) ? UsbBus.Usb3 : main.Bus;
            var usbC = each.Halves.Any(half => half.UsbC == true) ? true : main.UsbC;
            // A USB-C connector with both halves is named as the computer's port (#358): "USB-C port 1", in tree order.
            // When the system does not say, an oval connector in the device's _PLD is USB-C (#399).
            if ((usbC == true || (usbC == null && each.Halves.Any(half => PldShape(half) == PldOval))) && each.Halves.Count == 2)
            {
                name = string.Create(CultureInfo.InvariantCulture, $"USB-C port {++usbCPorts}");
            }
            return (new ComputerPort(main.Id, name, bus, usbC, i), (IReadOnlyList<UsbNode>)each.Halves);
        })];
    }

    /// <summary>
    /// The computer's connectors (#342): a USB 2 port and a USB 3 port are one connector when the devices on them have the
    /// same physical location (Windows' ACPI <c>_PLD</c>, which names the connector across controllers: on the owner's
    /// Asus the USB-C port's USB 3 half is on the Type-C controller and its USB 2 half on the PCH), or else when the hub
    /// reports them as companions. The USB 3 half comes first. Every other port is a connector of its own.
    /// </summary>
    /// <param name="known">The pairs seen earlier this session, by port id both ways: they stay one connector when only one
    /// half is occupied, or none, and no _PLD shows them together.</param>
    private static List<(IReadOnlyList<UsbNode> Halves, UsbNode Hub)> Connectors(List<(UsbNode Port, UsbNode Hub)> ports,
        IReadOnlyDictionary<string, string>? known)
    {
        var partner = new Dictionary<int, int>();
        // One USB 3 half and one that is not: firmware that gives several ports the same _PLD pairs no two USB 2 ports.
        void Pair(int a, int b)
        {
            if (a != b && !partner.ContainsKey(a) && !partner.ContainsKey(b)
                && (ports[a].Port.Bus == UsbBus.Usb3) != (ports[b].Port.Bus == UsbBus.Usb3))
            {
                partner[a] = b;
                partner[b] = a;
            }
        }
        var byId = ports.Select((each, i) => (each.Port.Id, Index: i)).GroupBy(each => each.Id).ToDictionary(group => group.Key, group => group.First().Index);
        for (var i = 0; i < ports.Count; i++)
        {
            if (known != null && known.TryGetValue(ports[i].Port.Id, out var remembered) && byId.TryGetValue(remembered, out var other))
            {
                Pair(i, other);
            }
        }
        var located = ports.Select((each, i) => (Location: each.Port.Children.FirstOrDefault()?.PhysicalLocation, Index: i))
            .Where(each => each.Location != null).GroupBy(each => each.Location!).Where(group => group.Count() == 2);
        foreach (var group in located)
        {
            Pair(group.First().Index, group.Last().Index);
        }
        for (var i = 0; i < ports.Count; i++)
        {
            if (ports[i].Port.CompanionPortId is { } companion && byId.TryGetValue(companion, out var other))
            {
                Pair(i, other);
            }
        }
        var connectors = new List<(IReadOnlyList<UsbNode>, UsbNode)>();
        for (var i = 0; i < ports.Count; i++)
        {
            if (!partner.TryGetValue(i, out var other))
            {
                connectors.Add(([ports[i].Port], ports[i].Hub));
            }
            else if (other > i)
            {
                var (first, second) = ports[other].Port.Bus == UsbBus.Usb3 && ports[i].Port.Bus != UsbBus.Usb3 ? (other, i) : (i, other);
                connectors.Add(([ports[first].Port, ports[second].Port], ports[first].Hub));
            }
        }
        return connectors;
    }

    private static IEnumerable<UsbNode> Flatten(UsbNode node) =>
        node.Children.Where(child => child.Kind == UsbNodeKind.Port).SelectMany(port => port.Children).SelectMany(Flatten).Prepend(node);

    // Vendor and product id: what makes two hubs or devices "the same" (#342); null when the system did not read them.
    private static string? Key(UsbNode node) =>
        node.VendorId is { } vendor && node.ProductId is { } product ? string.Create(CultureInfo.InvariantCulture, $"{vendor:X4}:{product:X4}") : null;

    // User-connectable or unknown ports of the root hub, and of hubs behind its ports that are not user-connectable.
    private static IEnumerable<(UsbNode Port, UsbNode Hub)> OwnPortNodes(UsbNode builtInHub) =>
        builtInHub.Children.SelectMany(port => Connectable(port) == false
            ? port.Children.Where(node => node.Kind == UsbNodeKind.Hub).SelectMany(OwnPortNodes)
            : [(port, builtInHub)]);

    // Whether the user can plug into the port: the system's answer, else what is on it says (#399, as #354 found on the
    // Asus): a node in the computer's own container, or with the _PLD user-visible bit clear, is built in; one outside
    // the computer, or user-visible, is on a port the user plugged into. Null when nothing says.
    internal static bool? Connectable(UsbNode port) =>
        port.UserConnectable ?? (port.Children.FirstOrDefault() is { } node
            ? node.InLocalMachine == true ? false
            : node.InLocalMachine == false ? true
            : PldByte(node, 8) is { } visible ? (visible & 1) != 0
            : null
            : null);

    // The _PLD shape (ACPI, bits 74 to 77) of the device on a port; null without a _PLD.
    private const int PldOval = 1;

    private static int? PldShape(UsbNode port) =>
        port.Children.FirstOrDefault() is { } node && PldByte(node, 9) is { } shape ? (shape >> 2) & 0xF : null;

    // Byte <paramref name="index"/> of the device's _PLD buffer, given as hex; null when it has none or it is too short.
    private static int? PldByte(UsbNode node, int index) =>
        node.PhysicalLocation is { } pld && pld.Length >= 2 * (index + 1)
        && int.TryParse(pld.AsSpan(2 * index, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value)
            ? value : null;
}
