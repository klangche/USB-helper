using System.Globalization;
using System.Text;
using UsbHelper.Core.Database;
using UsbHelper.Core.Detection;

namespace UsbHelper.Core.Diagnostics;

/// <summary>One logged event: when it happened and a short English text.</summary>
public sealed record LogEntry(DateTimeOffset Time, string Text)
{
    /// <summary>The entry as one line of the log export, with local date and time.</summary>
    public override string ToString() => $"{Time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)}  {Text}";
}

/// <summary>
/// Every event of this session, oldest first (owner decision in #85): start and loading stages, the database load
/// result, connects, disconnects, reconnects, operating system errors, profile check changes, cable marks and every
/// finding, the unknown ones included. Kept in memory only; <see cref="Export"/> writes it as text.
/// </summary>
public sealed class EventLog(TimeProvider? clock = null)
{
    private readonly TimeProvider clock = clock ?? TimeProvider.System;
    private readonly List<LogEntry> entries = [];
    // The findings of the last call to Findings, as their log texts: a finding is logged when it appears.
    private HashSet<string> findings = [];
    // The monitors of the last call to Displays; null before the first call and while they are unknown.
    private IReadOnlyList<DisplayMonitor>? displays;
    private bool displaysLogged;
    // The monitors shown under a USB node at the last call to DisplayLinks: the node id by monitor id.
    private Dictionary<string, string> links = [];
    // The company name and licensed email set now (#230); they head the export and survive Clear.
    private string? companyName;
    private string? licensedTo;
    // The line that names this session's instance (#341); it heads the export.
    private string? sessionLine;
    private string? portsTested;
    private readonly HashSet<string> loggedDifferences = [];
    private IReadOnlyList<string> portDifferences = [];

    private IReadOnlyList<string> outcomes = [];

    public IReadOnlyList<LogEntry> Entries => entries;

    /// <summary>Raised on the caller's thread for every new entry.</summary>
    public event Action<LogEntry>? Added;

    /// <summary>Raised on the caller's thread when the log is cleared.</summary>
    public event Action? Cleared;

    /// <summary>
    /// Empties the log (#206, "Refresh and clear log"), and forgets which findings, displays and links were logged, so
    /// they are logged again when they show.
    /// </summary>
    public void Clear()
    {
        entries.Clear();
        findings = [];
        displays = null;
        displaysLogged = false;
        links = [];
        loggedDifferences.Clear();
        outcomes = [];
        // Cleared while entries are held back: everything from here on is held, so Release never cuts past the end.
        heldAt = Math.Min(heldAt, 0);
        Cleared?.Invoke();
    }

    /// <summary>
    /// The first line of a session (#341): "USB-helper 0.11.0 started 2026-11-22 09:30" at launch, or "New session
    /// 2026-11-22 09:30 (USB-helper 0.11.0)" after "New session". The exported log's header has the same line.
    /// </summary>
    public void SessionStarted(string version, bool newSession = false)
    {
        var now = clock.GetLocalNow().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        sessionLine = newSession ? $"New session {now} (USB-helper {version})" : $"USB-helper {version} started {now}";
        Add(sessionLine);
    }

    public void Add(string text)
    {
        var entry = new LogEntry(clock.GetLocalNow(), text);
        entries.Add(entry);
        if (heldAt < 0)
        {
            Added?.Invoke(entry);
        }
    }

    // While a report file is viewed (owner 2026-12-22) what judging it writes is held back: not shown, not announced, and dropped
    // again by Release, so this computer's log never holds the file's lines.
    private int heldAt = -1;

    /// <summary>Starts holding back new entries (see above); does nothing when already holding.</summary>
    public void Hold() => heldAt = heldAt < 0 ? entries.Count : heldAt;

    /// <summary>Drops the entries made since <see cref="Hold"/> and shows new ones again.</summary>
    public void Release()
    {
        if (heldAt >= 0)
        {
            entries.RemoveRange(heldAt, entries.Count - heldAt);
            heldAt = -1;
        }
    }

    /// <summary>
    /// Logs events from the operating system's log (#600), each with the time the system gave it, oldest first. An event
    /// whose node is not in <paramref name="tree"/> (or has none) is logged without a device. They never change a rating.
    /// </summary>
    public void SystemEvents(IReadOnlyList<UsbNode> tree, IEnumerable<SystemLogEvent> events)
    {
        foreach (var item in events.OrderBy(item => item.Time))
        {
            var node = item.NodeId == null ? null : UsbTree.Find(tree, item.NodeId);
            var text = node == null
                ? $"System log: a device {SystemLogEvent.Text(item.Kind)} (not matched to a device in the tree)"
                : $"System log: {node.Name} {SystemLogEvent.Text(item.Kind)}";
            var entry = new LogEntry(TimeZoneInfo.ConvertTime(item.Time, clock.LocalTimeZone), text);
            entries.Add(entry);
            if (heldAt < 0)
            {
                Added?.Invoke(entry);
            }
        }
    }

    public void DatabaseLoaded(HardwareDatabase database)
    {
        Add($"Database loaded: {database.Platforms.Count} platform profiles, {database.Computers.Count} computer profiles, {database.Guides.Count} guides");
        // A guide that cannot be picked is hidden: the log does not name it, its maker or its papers.
        var hidden = database.Guides.Values.Where(guide => !guide.Selectable && guide.Id != Guide.BaseId).Select(guide => guide.Name).ToList();
        // The hidden hardware base first (#660): USB-IF's limits and their sources.
        foreach (var line in database.BaseLines.Where(line => !hidden.Any(name => line.Contains(name, StringComparison.OrdinalIgnoreCase))))
        {
            Add(line);
        }
        // Which version of each philosophy is used (#389); the base's own guide is not a philosophy (#660).
        foreach (var guide in database.Guides.Values.Where(guide => guide.Format >= 4 && guide.Id != Guide.BaseId && guide.Selectable)
            .OrderBy(guide => guide.Id, StringComparer.Ordinal))
        {
            Add(guide.VersionLine);
        }
    }

    public void DatabaseFailed(IReadOnlyList<DatabaseError> errors)
    {
        Add($"Database not loaded: {errors.Count} errors");
        foreach (var error in errors)
        {
            Add($"Database error: {error}");
        }
    }

    /// <summary>
    /// The first full read of the USB tree: per controller, its hubs per bus; per hub, which ports the operating system
    /// calls USB-C or not, the kind of every device, and every error it reports.
    /// </summary>
    public void TreeRead(IReadOnlyList<UsbNode> tree)
    {
        Add($"USB devices read: {tree.Count} controllers, {tree.Sum(controller => Below(controller, location: null).Count(item => item.Node.Kind == UsbNodeKind.Device))} devices");
        foreach (var controller in tree)
        {
            // #298: so a log shows how the operating system splits the hubs over the buses, without the user's marks.
            if (Topology.TopologyCounts.PerBus([controller]) is { Hubs: > 0 } perBus)
            {
                var unknown = perBus.UnknownBusHubs > 0 ? $"; {perBus.UnknownBusHubs} on ports whose bus is not reported" : "";
                Add($"Hubs of {controller.Name}: {perBus.HubsText}{(perBus.AnyBusKnown ? " (USB 2+USB 3)" : "")}{unknown}");
            }
            // #359: a USB4 dock is a router, not a hub; say so, with what reports it.
            if (controller.Usb4Routers is > 0 and var routers)
            {
                Add($"USB4 routers of {controller.Name}: {routers}{(controller.Usb4Link is { } link ? $" ({link})" : "")}");
            }
            // So the owner can check that the firmware reports its USB-C ports (#114).
            foreach (var hub in Below(controller, location: null).Select(item => item.Node).Where(node => node.Kind == UsbNodeKind.Hub))
            {
                var ports = hub.Children.Where(port => port.UsbC != null).Select(port => $"{port.Name} {(port.UsbC == true ? "yes" : "no")}").ToList();
                if (ports.Count > 0)
                {
                    Add($"USB-C ports of {hub.Name}: {string.Join(", ", ports)}");
                }
            }
            foreach (var (node, _) in Below(controller, location: null))
            {
                LogDeviceKind(node);
            }
            foreach (var (text, problem) in Problems(controller, location: null))
            {
                Add($"Error on {text}: {problem}");
            }
        }
    }

    /// <summary>
    /// Logs what <paramref name="changes"/> connect, disconnect and reconnect, and every operating system error that
    /// is new. Call before applying them to <paramref name="tree"/>.
    /// </summary>
    public void Changes(IReadOnlyList<UsbNode> tree, IReadOnlyList<UsbChange> changes)
    {
        foreach (var change in changes)
        {
            var hub = change.ParentId == null ? null : UsbTree.Find(tree, change.ParentId)?.Name;
            if (change.Kind == UsbChangeKind.Reconnected)
            {
                foreach (var node in change.Node.Children)
                {
                    Add($"Reconnected: {node.Name} on {change.Node.Name} of {hub}");
                }
                continue;
            }
            var before = change.ParentId == null && change.Kind == UsbChangeKind.Removed
                ? change.Node
                : UsbTree.Find(tree, change.Node.Id);
            var after = change.Kind == UsbChangeKind.Removed && change.ParentId == null ? null : change.Node;
            var location = hub == null ? null : $"{change.Node.Name} of {hub}";
            var old = before == null ? [] : Attached(before, location).ToList();
            var now = after == null ? [] : Attached(after, location).ToList();
            if (change.ParentId == null && change.Kind == UsbChangeKind.Added)
            {
                Add($"Connected: controller {change.Node.Name}");
            }
            if (after == null)
            {
                Add($"Disconnected: controller {change.Node.Name}");
            }
            foreach (var (node, port) in old.Where(item => now.All(other => other.Node.Id != item.Node.Id)))
            {
                Add($"Disconnected: {node.Name} from {port}");
            }
            var connected = now.Where(item => old.All(other => other.Node.Id != item.Node.Id)).ToList();
            foreach (var (node, port) in connected)
            {
                Add($"Connected: {node.Name} on {port}");
            }
            foreach (var (node, _) in connected)
            {
                LogDeviceKind(node);
            }
            if (after != null)
            {
                var known = before == null ? [] : Problems(before, location).ToHashSet();
                foreach (var (text, problem) in Problems(after, location).Where(item => !known.Contains(item)))
                {
                    Add($"Error on {text}: {problem}");
                }
            }
        }
    }

    /// <summary>
    /// The active monitors (#133): every one the first time, then each one connected or removed. An unknown list is
    /// logged once.
    /// </summary>
    public void Displays(IReadOnlyList<DisplayMonitor>? current)
    {
        if (current == null)
        {
            if (displays != null || !displaysLogged)
            {
                Add("Displays could not be read");
            }
        }
        else if (displays == null)
        {
            Add($"Displays read: {current.Count}");
            foreach (var monitor in current)
            {
                Add($"Display: {monitor}");
            }
        }
        else
        {
            foreach (var monitor in current.Where(monitor => displays.All(old => old.Id != monitor.Id)))
            {
                Add($"Display connected: {monitor}");
            }
            foreach (var monitor in displays.Where(old => current.All(monitor => monitor.Id != old.Id)))
            {
                Add($"Display disconnected: {monitor}");
            }
        }
        displays = current;
        displaysLogged = true;
    }

    /// <summary>
    /// Each monitor shown under a USB node because Windows puts both in one container (#143), when that starts or stops.
    /// A monitor that is gone is logged by <see cref="Displays"/>.
    /// </summary>
    public void DisplayLinks(MonitorPlacement placement, IReadOnlyList<UsbNode> tree)
    {
        var current = placement.Linked.SelectMany(pair => pair.Value.Select(monitor => (Monitor: monitor, NodeId: pair.Key)))
            .ToDictionary(link => link.Monitor.Id, link => link.NodeId);
        foreach (var (monitor, nodeId) in placement.Linked.SelectMany(pair => pair.Value.Select(monitor => (monitor, pair.Key))))
        {
            if (links.GetValueOrDefault(monitor.Id) != nodeId)
            {
                Add($"Display under a USB device: {monitor} under {UsbTree.Find(tree, nodeId)?.Name ?? nodeId} (same Windows container)");
            }
        }
        foreach (var monitor in placement.Unlinked.Where(monitor => links.ContainsKey(monitor.Id)))
        {
            Add($"Display no longer under a USB device: {monitor}");
        }
        links = current;
    }

    public void ProfileChecked(string label, bool isChecked) => Add($"Profile {(isChecked ? "checked" : "unchecked")}: {label}");

    /// <summary>A guide was picked in the profile menu (#286); null for none.</summary>
    public void GuidePicked(string? name) => Add($"Guide picked: {name ?? "none"}");

    /// <summary>A device kind selected by hand (#276), or removed (null): the device goes back to what the system reports.</summary>
    public void DeviceKindSelected(string name, UsbDeviceKind? kind) =>
        Add(kind is { } selected ? $"Device kind of {name} selected by hand: {DeviceKindText(selected)}"
            : $"Device kind of {name} selected by hand removed");

    /// <param name="name">The hub or device the marked line leads to.</param>
    /// <param name="mark">The mark, as the menu offers it (#307); null when the mark was removed.</param>

    public void CableMark(string name, Topology.CableMark? mark) =>
        Add(mark == null ? $"Cable mark removed from the line to {name}"
            : $"Cable mark: {mark}{(mark.IsActiveExtension ? " (active extension)" : "")} on the line to {name}");

    /// <summary>
    /// The current findings with the profile each belongs to (null: none checked). Each is logged when it appears; one
    /// that goes away and comes back is logged again.
    /// </summary>
    public void Findings(IEnumerable<(string? Profile, Finding Finding)> current)
    {
        // What was counted (#326), part by part with its origin; at least that when a part is unknown.
        static string Counted(Finding finding) =>
            finding.CountParts.Count == 0 ? ""
            : $" Counted{(finding.CountParts.Any(part => part.Count == null) ? " (at least)" : "")}: {string.Join(" + ", finding.CountParts)}.";
        var texts = current.Select(item =>
            $"Finding ({item.Profile ?? "no profile"}, {KindText(item.Finding.Kind)}): {item.Finding.SubjectName}: {item.Finding.Message}{Counted(item.Finding)}").ToList();
        foreach (var text in texts.Distinct().Where(text => !findings.Contains(text)))
        {
            Add(text);
        }
        findings = [.. texts];
    }

    /// <summary>
    /// The company name and the licensed email (#230), each null when not set: logged when they change, and the head of
    /// <see cref="Export"/>. Call at start and on every change.
    /// </summary>
    public void CompanyAndLicence(string? companyName, string? licensedTo)
    {
        if (companyName != this.companyName)
        {
            Add($"Company: {companyName ?? "none"}");
        }
        if (licensedTo != this.licensedTo)
        {
            Add($"Licensed to: {licensedTo ?? "none"}");
        }
        this.companyName = companyName;
        this.licensedTo = licensedTo;
    }

    /// <summary>
    /// The results grouped by outcome (#369), for the end of <see cref="Export"/>; logged when they change.
    /// </summary>
    public void Outcomes(IReadOnlyList<string> lines)
    {
        if (!lines.SequenceEqual(outcomes))
        {
            Add($"Results: {string.Join("; ", lines.Where(line => !line.StartsWith(' ')))}");
        }
        outcomes = lines;
    }

    /// <summary>
    /// "Ports tested" (#342): the summary and how the ports differ, for the end of <see cref="Export"/>. Each new
    /// difference is logged once when it appears.
    /// </summary>
    public void PortsTested(string summary, IReadOnlyList<string> differences)
    {
        // Each difference is logged once per session (#358), even if it goes and comes back.
        foreach (var difference in differences.Where(loggedDifferences.Add))
        {
            Add(difference);
        }
        portsTested = summary;
        portDifferences = differences;
    }

    /// <summary>
    /// The whole log as plain text, one line per entry, after the session line (#341) and the company and the licensed
    /// email when they are set.
    /// </summary>
    public string Export()
    {
        var text = new StringBuilder();
        if (sessionLine != null)
        {
            text.AppendLine(sessionLine);
        }
        if (companyName != null)
        {
            text.AppendLine($"Company: {companyName}");
        }
        if (licensedTo != null)
        {
            text.AppendLine($"Licensed to: {licensedTo}");
        }
        if (text.Length > 0)
        {
            text.AppendLine();
        }
        foreach (var entry in entries)
        {
            text.AppendLine(entry.ToString());
        }
        if (outcomes.Count > 0)
        {
            text.AppendLine().AppendLine("Results by outcome");
            foreach (var line in outcomes)
            {
                text.AppendLine(line);
            }
        }
        if (portsTested != null)
        {
            text.AppendLine().AppendLine("Ports tested").AppendLine(portsTested);
            foreach (var difference in portDifferences)
            {
                text.AppendLine(difference);
            }
        }
        return text.ToString();
    }

    // #274: the kind of a device as the operating system reports it; hubs, ports and controllers have none.
    private void LogDeviceKind(UsbNode node)
    {
        if (node.DeviceKind is { } kind)
        {
            Add($"Device kind of {node.Name}: {DeviceKindText(kind)}");
        }
    }

    private static string DeviceKindText(UsbDeviceKind kind) => kind switch
    {
        UsbDeviceKind.Camera => "camera",
        UsbDeviceKind.Audio => "audio",
        UsbDeviceKind.CameraAndAudio => "camera and audio",
        UsbDeviceKind.Neither => "neither camera nor audio",
        _ => "unknown",
    };

    private static string KindText(FactKind kind) => kind switch
    {
        FactKind.DetectedFact => "detected",
        FactKind.VerifiedDatabaseFact => "database",
        FactKind.PredictedRisk => "risk",
        _ => "unknown",
    };

    // Every hub and device on a port in or below node, with "Port N of Hub". location is node's own when it is a port.
    private static IEnumerable<(UsbNode Node, string Port)> Attached(UsbNode node, string? location)
    {
        foreach (var (child, port) in Below(node, location))
        {
            if (child.Kind is UsbNodeKind.Hub or UsbNodeKind.Device && port != null)
            {
                yield return (child, port);
            }
        }
    }

    // Every element with a problem in or below node: hubs and devices by name, ports as "Port N of Hub".
    private static IEnumerable<(string Text, string Problem)> Problems(UsbNode node, string? location) =>
        Below(node, location).Where(item => item.Node.Problem != null)
            .Select(item => (item.Node.Kind == UsbNodeKind.Port ? item.Port ?? item.Node.Name : item.Node.Name, item.Node.Problem!));

    // node and everything below it. For a hub or device: the port it is on ("Port N of Hub"); for a port: itself.
    private static IEnumerable<(UsbNode Node, string? Port)> Below(UsbNode node, string? location)
    {
        yield return (node, location);
        foreach (var child in node.Children)
        {
            var childLocation = node.Kind switch
            {
                UsbNodeKind.Hub => $"{child.Name} of {node.Name}",
                UsbNodeKind.Port => location,
                _ => null,
            };
            foreach (var item in Below(child, childLocation))
            {
                yield return item;
            }
        }
    }
}
