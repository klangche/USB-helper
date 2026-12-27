using UsbHelper.Core.Detection;
using UsbHelper.Core.Topology;

namespace UsbHelper.Core.Diagnostics;

/// <summary>A hub or device seen earlier in this session that is no longer connected.</summary>
/// <param name="Node">The hub or device as it was last seen.</param>
/// <param name="PortId">The port it was connected to.</param>
/// <param name="PortName">A readable name for that port, such as "Port 2 of Generic USB Hub".</param>
/// <param name="AncestorIds">The controller, hubs and ports it was behind, its own port included.</param>
public sealed record MissingDevice(UsbNode Node, string PortId, string PortName, IReadOnlyList<string> AncestorIds)
{
    /// <summary>When it came back (#543), for <see cref="SessionHistory.Reconnected"/>; null otherwise.</summary>
    public DateTimeOffset? At { get; init; }
}

/// <summary>
/// Every hub and device seen since the application started (owner decision in #2). A device that is gone
/// stays missing until it returns or <see cref="Clear"/> is called. A device that returns is reconnected (owner
/// decision in #54) until it leaves again or is cleared. Nothing is saved to disk.
/// Placeholders for devices the operating system could not identify are not remembered: once identified, the
/// same device gets its real id.
/// </summary>
public sealed class SessionHistory(TimeProvider? clock = null)
{
    private readonly TimeProvider clock = clock ?? TimeProvider.System;
    private readonly Dictionary<string, MissingDevice> seen = [];
    private readonly HashSet<string> gone = [];
    private readonly Dictionary<string, DateTimeOffset> reconnected = []; // When each came back (#543).

    /// <summary>The USB4 router last seen on each port, for the tree by port.</summary>
    public RouterMemory Routers { get; } = new();

    /// <summary>Remembers everything in <paramref name="tree"/>. Call after enumerating and after each change.</summary>
    public void Record(IReadOnlyList<UsbNode> tree)
    {
        var present = new HashSet<string>();
        foreach (var controller in tree)
        {
            foreach (var rootHub in controller.Children)
            {
                RecordBelow(rootHub, [controller.Id, rootHub.Id], present);
            }
        }
        foreach (var id in seen.Keys)
        {
            if (present.Contains(id))
            {
                if (gone.Remove(id))
                {
                    reconnected[id] = clock.GetLocalNow();
                }
            }
            // Out of sight behind something that cannot be read is not a drop: it may still be connected.
            else if (!seen[id].AncestorIds.Any(ancestor => UsbTree.Find(tree, ancestor) is { } node && TopologyCounts.CannotBeRead(node)))
            {
                gone.Add(id);
                reconnected.Remove(id);
            }
        }
    }

    /// <summary>
    /// Marks a device in the last recorded tree as reconnected: it dropped and came back so quickly that no
    /// recorded tree shows it gone (a <see cref="UsbChangeKind.Reconnected"/> change).
    /// </summary>
    public void Reconnect(string id)
    {
        if (seen.ContainsKey(id) && !gone.Contains(id))
        {
            reconnected[id] = clock.GetLocalNow();
        }
    }

    /// <summary>Everything seen this session that is not in <paramref name="tree"/>.</summary>
    public IReadOnlyList<MissingDevice> Missing(IReadOnlyList<UsbNode> tree) =>
        seen.Values.Where(device => UsbTree.Find(tree, device.Node.Id) == null).ToList();

    /// <summary>
    /// Everything in <paramref name="tree"/> that disconnected and came back this session, at the port where it is
    /// now, however long it was gone, with when it came back last.
    /// </summary>
    public IReadOnlyList<MissingDevice> Reconnected(IReadOnlyList<UsbNode> tree) =>
        [.. seen.Values.Where(device => reconnected.ContainsKey(device.Node.Id) && UsbTree.Find(tree, device.Node.Id) != null)
            .Select(device => device with { At = reconnected[device.Node.Id] })];

    /// <summary>
    /// The setup moved to another of the computer's ports (#342): what came back is neither missing nor reconnected (except back into the same port, which stays reconnected); what
    /// did not come back stays missing, on the same port of a hub that moved. Call after <see cref="Record"/> of the tree after the move.
    /// </summary>
    public void ApplyMove(SetupMove move)
    {
        FollowHubs(move);
        foreach (var (before, after) in move.Pairs)
        {
            if (before != after)
            {
                Clear(before);
            }
            // Back into the very same port is a drop that returned, such as a flaky cable or a jittery hub: that stays
            // "reconnected" until it is cleared by hand. Only a move to another port forgets it.
            if (move.From.Id != move.To.Id)
            {
                reconnected.Remove(after);
                gone.Remove(after);
            }
        }
    }

    // What is still gone from a hub that came back elsewhere goes with it, to the hub's port of the same number:
    // the old port is no more, and the device would have no row until it is back.
    private void FollowHubs(SetupMove move)
    {
        var ports = new Dictionary<string, (UsbNode Port, MissingDevice Hub)>();
        foreach (var (before, after) in move.Pairs.Where(pair => pair.Before != pair.After))
        {
            if (seen.TryGetValue(before, out var old) && seen.TryGetValue(after, out var hub))
            {
                foreach (var port in old.Node.Children)
                {
                    if (hub.Node.Children.FirstOrDefault(each => each.PortNumber == port.PortNumber && each.Name == port.Name) is { } same)
                    {
                        ports[port.Id] = (same, hub);
                    }
                }
            }
        }
        foreach (var id in gone)
        {
            var device = seen[id];
            var behind = device.AncestorIds.ToList();
            var at = behind.FindIndex(ports.ContainsKey);
            if (at < 0)
            {
                continue;
            }
            var (port, hub) = ports[behind[at]];
            // Further down, behind a hub that is gone too, only the way to the moved hub changes.
            var direct = behind[at] == device.PortId;
            seen[id] = device with
            {
                PortId = direct ? port.Id : device.PortId,
                PortName = direct ? $"{port.Name} of {hub.Node.Name}" : device.PortName,
                AncestorIds = [.. hub.AncestorIds, hub.Node.Id, port.Id, .. behind.Skip(at + 1)],
            };
        }
    }

    /// <summary>Forgets everything (#206, "Refresh and clear log"), as if the session had just started.</summary>
    public void Reset()
    {
        seen.Clear();
        gone.Clear();
        reconnected.Clear();
        Routers.Reset();
    }

    /// <summary>Forgets a missing or reconnected device, so it is no longer reported.</summary>
    public void Clear(string id)
    {
        seen.Remove(id);
        gone.Remove(id);
        reconnected.Remove(id);
    }

    private void RecordBelow(UsbNode hub, IReadOnlyList<string> ancestors, HashSet<string> present)
    {
        foreach (var port in hub.Children)
        {
            foreach (var node in port.Children)
            {
                if (!node.Id.StartsWith(port.Id + "|", StringComparison.Ordinal))
                {
                    seen[node.Id] = new MissingDevice(node, port.Id, $"{port.Name} of {hub.Name}", [.. ancestors, port.Id]);
                    present.Add(node.Id);
                }
                if (node.Kind == UsbNodeKind.Hub)
                {
                    RecordBelow(node, [.. ancestors, port.Id, node.Id], present);
                }
            }
        }
    }
}
