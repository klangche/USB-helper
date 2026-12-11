using System.Globalization;
using UsbHelper.Core.Database;
using UsbHelper.Core.Detection;
using UsbHelper.Core.Topology;

namespace UsbHelper.Core.Diagnostics;

/// <summary>
/// Judges a hub or device by the rules of a v4 guide (#327). Every rule that matches it applies (its measure, bus, device
/// kinds and platform); the strictest result wins. A count with an unknown part is "at least": over a limit it is
/// exceeded, within one it is unknown. Nothing comes from another guide.
/// </summary>
internal static class RuleJudge
{
    /// <summary>The device kinds of a node as base.yaml names them (#274): camera, audio or both. Never guessed.</summary>
    public static IReadOnlyList<string> KindsOf(UsbNode node) => node.DeviceKind switch
    {
        UsbDeviceKind.Camera => ["camera"],
        UsbDeviceKind.Audio => ["audio"],
        UsbDeviceKind.CameraAndAudio => ["camera", "audio"],
        _ => [],
    };

    /// <summary>The rules of <paramref name="guide"/> that apply to <paramref name="node"/> on <paramref name="bus"/>.</summary>
    public static IEnumerable<GuideRule> Matching(Guide guide, ResolvedProfile profile, UsbNode node, UsbBus? bus) =>
        guide.Rules.Where(rule => rule.AppliesOn(profile.Platform, profile.Chip)
            && (rule.Bus == null || bus == null || rule.Bus == (bus == UsbBus.Usb2 ? "usb2" : "usb3"))
            && (rule.Devices.Count == 0 || KindsOf(node).Intersect(rule.Devices).Any()));

    /// <summary>The guide has a number for this profile, so its results are known.</summary>
    public static bool AnyLimit(Guide guide, ResolvedProfile profile) =>
        guide.Rules.Any(rule => rule.AppliesOn(profile.Platform, profile.Chip) && (rule.Max ?? rule.Recommended) != null);

    /// <summary>The parts of <paramref name="measure"/> for a node, each with its origin (#326), weighted as the measure says.</summary>
    /// <param name="measured">
    /// True for the connected computer (#368): the hubs the system reports inside it replace the database value where the
    /// measure accepts <c>detected</c>. False for a ticked profile, which is judged with database values only.
    /// </param>
    public static IReadOnlyList<CountPart> Parts(GuideMeasure measure, Guide guide, ResolvedProfile profile, DevicePath path, UsbBus? bus, bool measured)
    {
        var parts = new List<CountPart>();
        void Add(string element, int? count, string origin)
        {
            var weight = measure.Weight(element);
            if (weight > 0 && count != 0)
            {
                parts.Add(new CountPart(element, count * weight, origin));
            }
        }
        Add(PathElements.RootHub, 1, "detected");
        if (measure.Weight(PathElements.ComputerHub) > 0)
        {
            // Hubs the system reports inside the computer (#330) take the place of the database value on this path, so
            // they are never counted twice.
            var detected = path.ComputerHubs.Count > 0 || path.ComputerHubsMeasured; // A hardware fact every philosophy takes (#659).
            var computerHub = measured && detected
                ? new CountPart(PathElements.ComputerHub, path.ComputerHubs.Count, path.ComputerHubs.Count > 0
                    ? $"detected: {string.Join(", ", path.ComputerHubs)}"
                    : path.BuiltIn ? "detected: none, built into the computer" : "detected: none, the device is outside the computer")
                : ComputerHub(measure, guide, profile, bus);
            // A ticked system never borrows this computer's measurement (#468, replacing #399): with no value of its own it
            // is not judged (NotDefined) with `detected`, and is "at least" with `open` (#574).
            parts.Add(computerHub with { Count = computerHub.Count * measure.Weight(PathElements.ComputerHub) });
        }
        foreach (var part in path.Parts(tiers: true))
        {
            Add(part.Element, part.Count, part.Origin);
        }
        // An active cable with a length (#331): the measure says how many metres make a tier on its bus.
        // shortcut: a model that states it adds no tiers (Ochno O-EC) still adds length tiers where a measure converts
        // length (Crestron); a model's tiers would need to replace them if such a guide approves such a model.
        // A passive cable adds no tiers (#372).
        foreach (var (port, mark) in path.Marks.Where(each => each.Mark.LengthCounts))
        {
            var cableBus = mark.Bus == UsbBus.Usb3 ? "usb3" : "usb2";
            if (measure.CableMetresPerTier.TryGetValue(cableBus, out var metresPerTier))
            {
                Add(PathElements.CableLength, mark.TiersFor(metresPerTier),
                    string.Create(CultureInfo.InvariantCulture, $"your mark on {port}: {mark}, a tier per {metresPerTier:0.#} m after the first"));
            }
        }
        if (measure.Weight(PathElements.Usb4Router) > 0)
        {
            // USB4 routers (#332): counted only where a measure counts them, never as hubs or tiers. Unknown stays "at least".
            if (path.Usb4Routers is { } routers)
            {
                Add(PathElements.Usb4Router, routers, $"detected: {path.Usb4Link ?? "USB4 link"}");
            }
            else
            {
                parts.Add(new CountPart(PathElements.Usb4Router, null, "not measured yet (#267)"));
            }
        }
        Add(PathElements.Device, 1, "detected");
        return parts;
    }

    /// <summary>
    /// The computer's own hubs on a bus: the profile's <c>computer_hubs</c> when it comes from evidence the measure
    /// accepts (a computer file or a chip's platform file); else the guide's own number for unknown; else unknown. A
    /// philosophy uses only the evidence it accepts (#541).
    /// </summary>
    public static CountPart ComputerHub(GuideMeasure measure, Guide guide, ResolvedProfile profile, UsbBus? bus)
    {
        var value = profile.Find("computer_hubs");
        var evidence = value == null ? null : value.File.StartsWith("computers/", StringComparison.Ordinal) ? "computer" : "chip";
        var count = ComputerHubs(profile, bus);
        var origin = value == null ? "" : evidence == "chip" ? $"{value.File} {profile.Chip}" : $"{value.File} computer_hubs";
        var accepted = evidence != null; // A hardware fact every philosophy takes (#659): `use` no longer refuses one.
        if (count != null && accepted)
        {
            return new CountPart(PathElements.ComputerHub, (int)count, origin);
        }
        // The philosophy's own number for unknown says how many (owner decision on #468).
        if (measure.ComputerHubUnknown is { } assumed)
        {
            return new CountPart(PathElements.ComputerHub, assumed, $"{guide.File}:{measure.ComputerHubUnknownLine} when unknown");
        }
        return new CountPart(PathElements.ComputerHub, null, value == null ? "not in the database"
            : count != null ? $"{origin}: not evidence {guide.Name} uses" : $"{origin}: unknown");
    }

    /// <summary>The computer's own hubs on a bus from its computer or chip file; null when unknown.</summary>
    public static long? ComputerHubs(ResolvedProfile profile, UsbBus? bus)
    {
        var value = profile.Find("computer_hubs");
        if (value == null)
        {
            return null;
        }
        var key = bus switch { UsbBus.Usb2 => "usb2", UsbBus.Usb3 => "usb3", _ => null };
        return value.Kind == ValueKind.Mapping
            ? key != null ? value.Find(key)?.Scalar as long? : value.Fields.Values.Select(each => each.Scalar as long?).Max()
            : value.Scalar as long?;
    }

    /// <summary>
    /// USB's own maximum (#658): the tiers of a path as the hardware has them, the root hub, the computer's own hubs (as
    /// measured on this computer, else its computer or chip file), the hubs and marked hubs, and the device, against
    /// <c>usb.max_tiers</c> in base.yaml. It judges every system, whatever philosophy is picked. An unknown computer hub
    /// counts as none, so the count is at least what it says. Null when within the maximum or no maximum is known.
    /// </summary>
    public static Finding? OverUsbMaximum(ResolvedProfile profile, UsbNode node, UsbBus? bus, DevicePath path, bool measured)
    {
        if (profile.Find("usb.max_tiers") is not { Scalar: long max } limit)
        {
            return null;
        }
        var detected = measured && (path.ComputerHubs.Count > 0 || path.ComputerHubsMeasured);
        var computerHub = detected
            ? new CountPart(PathElements.ComputerHub, path.ComputerHubs.Count, "detected")
            : new CountPart(PathElements.ComputerHub, (int?)ComputerHubs(profile, bus), ComputerHubs(profile, bus) == null ? "not in the database" : profile.Find("computer_hubs")!.File);
        List<CountPart> parts = [new CountPart(PathElements.RootHub, 1, "detected"), computerHub, .. path.Parts(tiers: true), new CountPart(PathElements.Device, 1, "detected")];
        var actual = parts.Sum(part => part.Count ?? 0);
        if (actual <= max)
        {
            return null;
        }
        var atLeast = computerHub.Count == null ? "at least " : "";
        return new Finding(FactKind.PredictedRisk, node.Id, node.Name, string.Create(CultureInfo.InvariantCulture,
            $"USB-IF: Tier {atLeast}{actual}, USB limit {max} (usb.max_tiers, {limit.File}: USB 2.0 specification, section 4.1.1)."))
        { CountParts = parts };
    }

    /// <summary>
    /// True when <paramref name="guide"/> cannot judge <paramref name="profile"/> (#468): it does not cover its operating
    /// system or chip, or, for a ticked system (not <paramref name="measured"/>), a rule counts the computer's own hubs and
    /// neither the profile nor the guide gives a number for them. Such a system is grey, never judged. A value for only one
    /// bus counts as defined; the other bus is then "at least". A measure whose unknown is <c>at least</c> (<c>open</c>) is
    /// judged as a minimum instead (#574): above a limit it is exceeded, within it unknown.
    /// </summary>
    public static bool NotDefined(Guide guide, ResolvedProfile profile, bool measured) =>
        !guide.Covers(profile)
        || (!measured && guide.Rules.Where(rule => rule.AppliesOn(profile.Platform, profile.Chip))
            .Select(rule => guide.MeasureDefinitions[rule.Measure])
            .Any(measure => measure.Weight(PathElements.ComputerHub) > 0 && measure.ComputerHubUnknownDetected
                && ComputerHub(measure, guide, profile, null).Count == null));

    /// <summary>The finding for a system <see cref="NotDefined"/> (#468).</summary>
    public static string NotDefinedText(Guide guide) =>
        $"OS and/or chip is not defined in the {guide.Name} philosophy. Stability is not judged on this philosophy.";

    /// <summary>
    /// The node's status by every matching rule, and one finding for the strictest limit it exceeds (#742): a device that
    /// matches two rules of the same measure (every device and audio) is told once, with the lower limit.
    /// </summary>
    public static ConnectionStatus Judge(
        Guide guide, ResolvedProfile profile, UsbNode node, UsbBus? bus, DevicePath path, List<Finding> findings, bool measured)
    {
        var status = ConnectionStatus.Green;
        var overMax = new List<(string Measure, long Limit, Finding Finding)>();
        var overRecommended = new List<(string Measure, long Limit, Finding Finding)>();
        foreach (var rule in Matching(guide, profile, node, bus))
        {
            var measure = guide.MeasureDefinitions[rule.Measure];
            var parts = Parts(measure, guide, profile, path, bus, measured);
            var actual = parts.Sum(part => part.Count ?? 0);
            var open = parts.Any(part => part.Count == null);
            var quote = rule.Quote == null ? "" : $" \"{rule.Quote}\"";
            var source = rule.Source != null && guide.SourceDefinitions.GetValueOrDefault(rule.Source) is { } found
                ? $" ({found.Title ?? found.Id}{(found.Version == null ? "" : $", {found.Version}")})" : "";
            if (rule.Max is { } max && actual > max)
            {
                overMax.Add((rule.Measure, max, new Finding(FactKind.PredictedRisk, node.Id, node.Name,
                    $"{guide.Name}: {Over(rule.Measure, actual, open, parts, $"limit {max}")}{quote}{source}")
                { CountParts = parts }));
            }
            else if (rule.Recommended is { } recommended && actual > recommended)
            {
                overRecommended.Add((rule.Measure, recommended, new Finding(FactKind.PredictedRisk, node.Id, node.Name,
                    $"{guide.Name}: {Over(rule.Measure, actual, open, parts, $"recommended limit {recommended}")}{quote}{source}")
                { CountParts = parts }));
            }
            else if (open && (rule.Max ?? rule.Recommended) != null)
            {
                status = Max(status, ConnectionStatus.Grey);
            }
        }
        // Per measure only the strictest limit is told (#528, #742): a camera with audio, or an audio device under the
        // limit for every device and the stricter one for audio, gives one warning, not two.
        static IEnumerable<Finding> Strictest(List<(string Measure, long Limit, Finding Finding)> over) =>
            over.GroupBy(each => each.Measure).Select(group => group.MinBy(each => each.Limit).Finding);
        if (overMax.Count > 0)
        {
            findings.AddRange(Strictest(overMax));
            return ConnectionStatus.Purple;
        }
        findings.AddRange(Strictest(overRecommended));
        return overRecommended.Count > 0 ? Max(status, ConnectionStatus.Orange) : status;
    }

    /// <summary>
    /// "Tier 6, recommended limit 5." in plain words (#742), the count as the measure names it. When the computer's own
    /// hubs come from the database (a ticked system, not this computer), they are named, since the tree shows this
    /// computer's tiers and the count would otherwise look one off.
    /// </summary>
    internal static string Over(string measure, int actual, bool open, IReadOnlyList<CountPart> parts, string limit)
    {
        var name = measure switch
        {
            "tiers" => "Tier",
            "chain" => "Hub chain",
            "room" => "Hubs in the room",
            "routers" => "USB4 routers",
            _ => measure.Length == 0 ? measure : char.ToUpperInvariant(measure[0]) + measure[1..],
        };
        var atLeast = open ? "at least " : "";
        var hubs = parts.FirstOrDefault(part => part.Element == PathElements.ComputerHub) is { Count: > 0 and var count } computerHub
            && !computerHub.Origin.StartsWith("detected", StringComparison.Ordinal)
            ? count == 1 ? " The computer's own hub adds 1." : $" The computer's own hubs add {count}."
            : "";
        return string.Create(CultureInfo.InvariantCulture, $"{name} {atLeast}{actual}, {limit}.{hubs}");
    }

    private static ConnectionStatus Max(ConnectionStatus a, ConnectionStatus b) => a > b ? a : b;
}
