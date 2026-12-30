using System.Globalization;
using UsbHelper.App.Resources;
using UsbHelper.Core.Database;

namespace UsbHelper.App;

/// <summary>
/// A guide's limits (#327), generated from its rules, never written by hand: one short line per limit, the same in the
/// menu's hover, in the details panel and in a camera or audio symbol's hover, for example "Tiers: recommended ≤5, max 7"
/// and "Camera and audio: recommended ≤4, max 7". Two rules that differ only in camera and audio are one line. A limit
/// the guide does not set is left out. Every word comes from the strings file.
/// </summary>
public static class GuideLine
{
    /// <param name="platforms">The platform profiles, for the names of a rule's platforms and chips.</param>
    public static string For(Guide guide, IReadOnlyDictionary<string, ResolvedProfile>? platforms = null) =>
        guide.NeedsNewerApp ? Strings.GuideNeedsNewer : string.Join('\n', Lines(guide, platforms).Select(line => line.Text));

    /// <summary>Each line with the rules it says.</summary>
    public static IReadOnlyList<(IReadOnlyList<GuideRule> Rules, string Text)> Lines(Guide guide, IReadOnlyDictionary<string, ResolvedProfile>? platforms = null)
    {
        var lines = new List<(IReadOnlyList<GuideRule>, string)>();
        var rules = guide.Rules.ToList();
        while (rules.Count > 0)
        {
            var rule = rules[0];
            rules.RemoveAt(0);
            List<GuideRule> said = [rule];
            var devices = rule.Devices.ToList();
            // Camera, audio, microphone and speaker rules with the same numbers are one line.
            while (devices.Count > 0 && rules.FirstOrDefault(other => SameExceptKind(rule, other, devices)) is { } twin)
            {
                rules.Remove(twin);
                said.Add(twin);
                devices.Add(twin.Devices[0]);
            }
            List<string> label = [.. rule.On.Select(on => PlaceName(on, platforms))];
            if (rule.Bus != null)
            {
                label.Add(rule.Bus == "usb2" ? Strings.GuideLineUsb2 : Strings.GuideLineUsb3);
            }
            if (devices.Count > 0)
            {
                label.Add(Join(devices.Select(KindName).ToList()));
            }
            // "Camera and audio" alone means tiers, the usual measure; any other measure is named.
            if (devices.Count == 0 || rule.Measure != "tiers")
            {
                label.Add(MeasureName(rule.Measure));
            }
            var name = string.Join(", ", label);
            name = char.ToUpper(name[0], CultureInfo.CurrentCulture) + name[1..];
            lines.Add((said, string.Format(CultureInfo.CurrentCulture, Strings.GuideLineScope, name, Values(rule))));
        }
        return lines;
    }

    // "recommended ≤4, max 7", "max 5" or "no limit".
    private static string Values(GuideRule rule)
    {
        var values = new List<string>();
        if (rule.Recommended is { } recommended)
        {
            values.Add(string.Format(CultureInfo.CurrentCulture, Strings.GuideLineRecommended, recommended));
        }
        if (rule.Max is { } max)
        {
            values.Add(string.Format(CultureInfo.CurrentCulture, Strings.GuideLineMax, max));
        }
        return values.Count == 0 ? Strings.GuideLineNone : string.Join(", ", values);
    }

    /// <summary>What a measure adds up, in words, for example "hub chain: the computer's own hubs + hubs + marked hubs".</summary>
    public static string Counts(GuideMeasure measure) =>
        string.Format(CultureInfo.CurrentCulture, Strings.GuideInfoCounts, MeasureName(measure.Id), string.Join(" + ", measure.Counts.Select(element =>
            ElementName(element) + (measure.Weights.GetValueOrDefault(element, 1) is var weight and not 1
                ? string.Format(CultureInfo.CurrentCulture, Strings.GuideInfoWeight, weight) : ""))));

    private static string ElementName(string element) => element switch
    {
        "root_hub" => Strings.GuideElementRootHub,
        "computer_hub" => Strings.GuideElementComputerHub,
        "hub" => Strings.GuideElementHub,
        "marked_hub" => Strings.GuideElementMarkedHub,
        "cable_length" => Strings.GuideElementCableLength,
        "usb4_router" => Strings.GuideElementUsb4Router,
        "device" => Strings.GuideElementDevice,
        _ => element,
    };

    private static bool SameExceptKind(GuideRule rule, GuideRule other, List<string> said) =>
        rule.Devices is [not "hid"] && other.Devices.Count == 1 && other.Devices[0] != "hid" && !said.Contains(other.Devices[0])
        && other.Measure == rule.Measure && other.Bus == rule.Bus && other.On.SequenceEqual(rule.On)
        && other.Recommended == rule.Recommended && other.Max == rule.Max
        && other.RecommendedNone == rule.RecommendedNone && other.MaxNone == rule.MaxNone;

    private static string MeasureName(string measure) => measure switch
    {
        "chain" => Strings.GuideMeasureChain,
        "tiers" => Strings.GuideMeasureTiers,
        "room" => Strings.GuideMeasureRoom,
        _ => string.Format(CultureInfo.CurrentCulture, Strings.GuideMeasureOther, measure),
    };

    private static string KindName(string kind) => kind switch
    {
        "camera" => Strings.GuideLineCameras,
        "audio" => Strings.GuideLineAudio,
        "microphone" => Strings.GuideLineMicrophone,
        "speaker" => Strings.GuideLineSpeaker,
        "hid" => Strings.GuideLineHid,
        _ => kind, // Not reached: the loader accepts only the kinds above.
    };

    // "cameras and audio".
    private static string Join(IReadOnlyList<string> names) =>
        names.Count == 1 ? names[0] : string.Format(CultureInfo.CurrentCulture, Strings.GuideLineAnd, string.Join(", ", names.Take(names.Count - 1)), names[^1]);

    // "windows/amd" is "Windows AMD", by the platform profile's names.
    private static string PlaceName(string on, IReadOnlyDictionary<string, ResolvedProfile>? platforms)
    {
        var parts = on.Split('/');
        var profile = platforms?.Values.FirstOrDefault(profile => profile.Platform == parts[0] && (parts.Length == 1 || profile.Chip == parts[1]));
        return profile == null ? on : parts.Length == 1 ? profile.PlatformName : $"{profile.PlatformName} {profile.ChipName}";
    }
}
