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
            var detected = (path.ComputerHubs.Count > 0 || path.ComputerHubsMeasured) && measure.ComputerHubFrom.Contains("detected");
            var computerHub = measured && detected
                ? new CountPart(PathElements.ComputerHub, path.ComputerHubs.Count, path.ComputerHubs.Count > 0
                    ? $"detected: {string.Join(", ", path.ComputerHubs)}"
                    : path.BuiltIn ? "detected: none, built into the computer" : "detected: none, the device is outside the computer")
                : ComputerHub(measure, guide, profile, bus);
            // A ticked system never borrows this computer's measurement (#468, replacing #399): with no value of its own it
            // is not judged (NotDefined).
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
    /// accepts (a computer file or a chip's platform file); else the guide's own number for unknown; else, as USB-IF does,
    /// from any computer file or chip value (#468: USB-IF is the default where a philosophy does not say); else unknown.
    /// </summary>
    public static CountPart ComputerHub(GuideMeasure measure, Guide guide, ResolvedProfile profile, UsbBus? bus)
    {
        var value = profile.Find("computer_hubs");
        var evidence = value == null ? null : value.File.StartsWith("computers/", StringComparison.Ordinal) ? "computer" : "chip";
        long? count = null;
        if (value != null)
        {
            var key = bus switch { UsbBus.Usb2 => "usb2", UsbBus.Usb3 => "usb3", _ => null };
            count = value.Kind == ValueKind.Mapping
                ? key != null ? value.Find(key)?.Scalar as long? : value.Fields.Values.Select(each => each.Scalar as long?).Max()
                : value.Scalar as long?;
        }
        var origin = value == null ? "" : evidence == "chip" ? $"{value.File} {profile.Chip}" : $"{value.File} computer_hubs";
        var accepted = evidence != null && measure.ComputerHubFrom.Contains(evidence);
        if (count != null && accepted)
        {
            return new CountPart(PathElements.ComputerHub, (int)count, origin);
        }
        // The philosophy's own number for unknown says how many (owner decision on #468); only where it says nothing is
        // USB-IF the default: the computer file or chip value, also evidence the measure leaves out.
        if (measure.ComputerHubUnknown is { } assumed)
        {
            return new CountPart(PathElements.ComputerHub, assumed, $"{guide.File}:{measure.ComputerHubUnknownLine} when unknown");
        }
        if (count != null)
        {
            return new CountPart(PathElements.ComputerHub, (int)count, $"{origin}, as USB-IF counts it: {guide.Name} does not say");
        }
        return new CountPart(PathElements.ComputerHub, null, value == null ? "not in the database" : $"{origin}: unknown");
    }

    /// <summary>
    /// True when <paramref name="guide"/> cannot judge <paramref name="profile"/> (#468): it does not cover its operating
    /// system or chip, or, for a ticked system (not <paramref name="measured"/>), a rule counts the computer's own hubs and
    /// neither the profile nor the guide gives a number for them. Such a system is grey, never judged. A value for only one
    /// bus counts as defined; the other bus is then "at least".
    /// </summary>
    public static bool NotDefined(Guide guide, ResolvedProfile profile, bool measured) =>
        !guide.Covers(profile)
        || (!measured && guide.Rules.Where(rule => rule.AppliesOn(profile.Platform, profile.Chip))
            .Select(rule => guide.MeasureDefinitions[rule.Measure])
            .Any(measure => measure.Weight(PathElements.ComputerHub) > 0 && ComputerHub(measure, guide, profile, null).Count == null));

    /// <summary>The finding for a system <see cref="NotDefined"/> (#468).</summary>
    public static string NotDefinedText(Guide guide) =>
        $"OS and/or chip is not defined in the {guide.Name} philosophy. Stability is not judged on this philosophy.";

    /// <summary>The node's status by every matching rule, and a finding for each limit it exceeds.</summary>
    public static ConnectionStatus Judge(
        Guide guide, ResolvedProfile profile, UsbNode node, UsbBus? bus, DevicePath path, List<Finding> findings, bool measured)
    {
        var status = ConnectionStatus.Green;
        var overMax = new List<Finding>();
        var overRecommended = new List<Finding>();
        foreach (var rule in Matching(guide, profile, node, bus))
        {
            var measure = guide.MeasureDefinitions[rule.Measure];
            var parts = Parts(measure, guide, profile, path, bus, measured);
            var actual = parts.Sum(part => part.Count ?? 0);
            var open = parts.Any(part => part.Count == null);
            var atLeast = open ? "at least " : "";
            var quote = rule.Quote == null ? "" : $" \"{rule.Quote}\"";
            var source = rule.Source != null && guide.SourceDefinitions.GetValueOrDefault(rule.Source) is { } found
                ? $" ({found.Title ?? found.Id}{(found.Version == null ? "" : $", {found.Version}")})" : "";
            if (rule.Max is { } max && actual > max)
            {
                overMax.Add(new Finding(FactKind.PredictedRisk, node.Id, node.Name, string.Create(CultureInfo.InvariantCulture,
                    $"{guide.Name}: {rule.Measure} {atLeast}{actual} exceeds the maximum {max}.{quote}{source}"))
                { CountParts = parts });
            }
            else if (rule.Recommended is { } recommended && actual > recommended)
            {
                overRecommended.Add(new Finding(FactKind.PredictedRisk, node.Id, node.Name, string.Create(CultureInfo.InvariantCulture,
                    $"{guide.Name}: {rule.Measure} {atLeast}{actual} exceeds the recommended {recommended}.{quote}{source}"))
                { CountParts = parts });
            }
            else if (open && (rule.Max ?? rule.Recommended) != null)
            {
                status = Max(status, ConnectionStatus.Grey);
            }
        }
        // Two rules with the same limit (a camera with audio: cameras and audio) give one warning, not two (#528).
        if (overMax.Count > 0)
        {
            findings.AddRange(overMax.DistinctBy(finding => finding.Message));
            return ConnectionStatus.Purple;
        }
        findings.AddRange(overRecommended.DistinctBy(finding => finding.Message));
        return overRecommended.Count > 0 ? Max(status, ConnectionStatus.Orange) : status;
    }

    private static ConnectionStatus Max(ConnectionStatus a, ConnectionStatus b) => a > b ? a : b;
}
