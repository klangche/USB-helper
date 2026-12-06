using UsbHelper.Core.Database;
using UsbHelper.Core.Detection;
using UsbHelper.Core.Diagnostics;
using UsbHelper.Core.Topology;
using static UsbHelper.Core.Tests.Detection.TestTree;

namespace UsbHelper.Core.Tests.Database;

/// <summary>
/// Golden tables (#540): today's result per philosophy on the real v4 files, so every later change shows exactly which
/// row moved. A row is a setup, judged once for this computer (measured) and once as a ticked system (database values),
/// and gives the status and each count with its origins (<see cref="CountPart"/>).
/// </summary>
public class PhilosophyGoldenTests
{
    private static readonly HardwareDatabase Db = HardwareDatabase.LoadV4(
        Directory.EnumerateFiles(RealDatabaseV4Tests.Folder(), "*.yaml", SearchOption.AllDirectories)
            .ToDictionary(path => Path.GetRelativePath(RealDatabaseV4Tests.Folder(), path).Replace('\\', '/'), File.ReadAllText));

    private const string Target = "DEVICE";

    // A chain of hubs named HUB1, HUB2, ... in front of the device.
    private static UsbNode Chain(int hubs, UsbNode device, string name = "HUB", int from = 1) =>
        hubs == 0 ? device : Hub($"{name}{from}", Chain(hubs - 1, device, name, from + 1));

    // A Mac reports its tier limit (#330): 7 less its hidden hubs. A Windows PC puts the first external hub outside its own
    // container, so it measures no hub of its own in front of it.
    private static IReadOnlyList<UsbNode> Mac(UsbNode below, int hiddenHubs = 1) =>
        [Controller("C1", Hub("ROOT", below)) with { TierLimit = UsbNode.SpecificationTiers - hiddenHubs }];

    private static IReadOnlyList<UsbNode> Pc(UsbNode below) => [Controller("C1", Hub("ROOT", below with { InLocalMachine = false }))];

    private static ResolvedProfile WindowsIntel => Db.Platforms["windows-intel"];

    private static ResolvedProfile MSeries => Db.Platforms["macos-apple-silicon"];

    /// <summary>The status of <see cref="Target"/> and every count of the rules that match it, each with its parts.</summary>
    private static string Row(string guideId, ResolvedProfile profile, IReadOnlyList<UsbNode> tree, bool measured,
        IReadOnlyDictionary<string, CableMark>? marks = null)
    {
        var guide = Db.Guides[guideId];
        var status = DiagnosticEvaluator.Evaluate(tree, profile, [], externalDisplays: 0, marks: marks, guide: guide, measured: measured).Connections[Target];
        if (RuleJudge.NotDefined(guide, profile, measured))
        {
            return $"{status}: not judged";
        }
        var (node, bus) = Find(tree, null)!.Value;
        var path = TopologyCounts.Paths(tree, marks)[Target];
        var counts = RuleJudge.Matching(guide, profile, node, bus).Select(rule => rule.Measure).Distinct().Select(measure =>
        {
            var parts = RuleJudge.Parts(guide.MeasureDefinitions[measure], guide, profile, path, bus, measured);
            var atLeast = parts.Any(part => part.Count == null) ? "at least " : "";
            return $"{measure} {atLeast}{parts.Sum(part => part.Count ?? 0)} = {string.Join(" + ", parts)}";
        });
        return $"{status}: {string.Join("; ", counts)}";
    }

    private static (UsbNode Node, UsbBus? Bus)? Find(IEnumerable<UsbNode> nodes, UsbBus? bus)
    {
        foreach (var node in nodes)
        {
            if (node.Id == Target)
            {
                return (node, bus);
            }
            if (Find(node.Children, node.Kind == UsbNodeKind.Port ? node.Bus : bus) is { } found)
            {
                return found;
            }
        }
        return null;
    }

    private static void AssertRows(string guide, ResolvedProfile profile, IReadOnlyList<UsbNode> tree, string measured, string ticked,
        IReadOnlyDictionary<string, CableMark>? marks = null)
    {
        Assert.Equal(measured, Row(guide, profile, tree, measured: true, marks));
        Assert.Equal(ticked, Row(guide, profile, tree, measured: false, marks));
    }

    // Ochno's worked examples A-F (ochno-2026-12-01.yaml notes, derived by USB-Helper, owner 2026-11-22).
    // A dock has 2 hubs, an AOC 1, a videobar 1 with the camera behind it, an Ethernet extender 2.
    private static UsbNode Room(params string[] hubs) => To(Target, hubs);

    private static UsbNode To(string device, params string[] hubs) => hubs.Reverse().Aggregate(Device(device), (below, hub) => Hub(hub, below));

    [Fact]
    public void OchnoA_WindowsIntelDockAocVideobar() => AssertRows("ochno", WindowsIntel, Pc(Room("DOCK1", "DOCK2", "AOC", "VIDEOBAR")),

        "Green: chain 4 = computer_hub 0 detected: none, the device is outside the computer + hub 4 detected: DOCK1, DOCK2, AOC, VIDEOBAR; room 4 = hub 4 detected: DOCK1, DOCK2, AOC, VIDEOBAR",
        "Green: chain 4 = computer_hub 0 platforms/windows.yaml intel + hub 4 detected: DOCK1, DOCK2, AOC, VIDEOBAR; room 4 = hub 4 detected: DOCK1, DOCK2, AOC, VIDEOBAR");

    [Fact]
    public void OchnoB_TheSameRoomOnAnMSeriesMac() => AssertRows("ochno", MSeries, Mac(Room("DOCK1", "DOCK2", "AOC", "VIDEOBAR")),

        "Green: chain 5 = computer_hub 1 detected: C1 tier limit 6 + hub 4 detected: DOCK1, DOCK2, AOC, VIDEOBAR; room 4 = hub 4 detected: DOCK1, DOCK2, AOC, VIDEOBAR",
        "Green: chain 5 = computer_hub 1 platforms/macos.yaml apple-silicon + hub 4 detected: DOCK1, DOCK2, AOC, VIDEOBAR; room 4 = hub 4 detected: DOCK1, DOCK2, AOC, VIDEOBAR");

    [Fact]
    public void OchnoC_WindowsIntelDockExtenderVideobar() => AssertRows("ochno", WindowsIntel, Pc(Room("DOCK1", "DOCK2", "EXT1", "EXT2", "VIDEOBAR")),

        "Purple: chain 5 = computer_hub 0 detected: none, the device is outside the computer + hub 5 detected: DOCK1, DOCK2, EXT1, EXT2, VIDEOBAR; room 5 = hub 5 detected: DOCK1, DOCK2, EXT1, EXT2, VIDEOBAR",
        "Purple: chain 5 = computer_hub 0 platforms/windows.yaml intel + hub 5 detected: DOCK1, DOCK2, EXT1, EXT2, VIDEOBAR; room 5 = hub 5 detected: DOCK1, DOCK2, EXT1, EXT2, VIDEOBAR");

    [Fact]
    public void OchnoC_TheSameRoomOnAnMSeriesMac() => AssertRows("ochno", MSeries, Mac(Room("DOCK1", "DOCK2", "EXT1", "EXT2", "VIDEOBAR")),

        "Purple: chain 6 = computer_hub 1 detected: C1 tier limit 6 + hub 5 detected: DOCK1, DOCK2, EXT1, EXT2, VIDEOBAR; room 5 = hub 5 detected: DOCK1, DOCK2, EXT1, EXT2, VIDEOBAR",
        "Purple: chain 6 = computer_hub 1 platforms/macos.yaml apple-silicon + hub 5 detected: DOCK1, DOCK2, EXT1, EXT2, VIDEOBAR; room 5 = hub 5 detected: DOCK1, DOCK2, EXT1, EXT2, VIDEOBAR");

    // MacBook Neo: 2 internal hubs (Lightware). The database has no file for it yet (#517): measured, it reports tier
    // limit 5; ticked, the M-series chip value counts 1.
    [Fact]
    public void OchnoD_TwoInternalHubs() => AssertRows("ochno", MSeries, Mac(Room("DOCK1", "DOCK2", "AOC", "VIDEOBAR"), hiddenHubs: 2),

        "Purple: chain 6 = computer_hub 2 detected: C1 tier limit 5, C1 tier limit 5 + hub 4 detected: DOCK1, DOCK2, AOC, VIDEOBAR; room 4 = hub 4 detected: DOCK1, DOCK2, AOC, VIDEOBAR",
        "Green: chain 5 = computer_hub 1 platforms/macos.yaml apple-silicon + hub 4 detected: DOCK1, DOCK2, AOC, VIDEOBAR; room 4 = hub 4 detected: DOCK1, DOCK2, AOC, VIDEOBAR");

    // An active electrical cable uses 2 hubs on USB 2 and none on USB 3: the camera on USB 3, the microphone on USB 2.
    [Fact]
    public void OchnoE_CameraOnUsb3() => AssertRows("ochno", MSeries,
        [Controller("C1", RootWithBuses("ROOT", To("MICROPHONE", "DOCK1", "DOCK2", "CABLE1", "CABLE2", "VIDEOBAR"),
            Room("DOCK3", "DOCK4", "VIDEOBAR3"))) with { TierLimit = 6 }],

        "Green: chain 4 = computer_hub 1 detected: C1 tier limit 6 + hub 3 detected: DOCK3, DOCK4, VIDEOBAR3; room 3 = hub 3 detected: DOCK3, DOCK4, VIDEOBAR3",
        "Green: chain 4 = computer_hub 1 platforms/macos.yaml apple-silicon + hub 3 detected: DOCK3, DOCK4, VIDEOBAR3; room 3 = hub 3 detected: DOCK3, DOCK4, VIDEOBAR3");

    [Fact]
    public void OchnoE_MicrophoneOnUsb2() => AssertRows("ochno", MSeries,
        [Controller("C1", RootWithBuses("ROOT", Room("DOCK1", "DOCK2", "CABLE1", "CABLE2", "VIDEOBAR"),
            To("CAMERA", "DOCK3", "DOCK4", "VIDEOBAR3"))) with { TierLimit = 6 }],

        "Purple: chain 6 = computer_hub 1 detected: C1 tier limit 6 + hub 5 detected: DOCK1, DOCK2, CABLE1, CABLE2, VIDEOBAR; room 5 = hub 5 detected: DOCK1, DOCK2, CABLE1, CABLE2, VIDEOBAR",
        "Purple: chain 6 = computer_hub 1 platforms/macos.yaml apple-silicon + hub 5 detected: DOCK1, DOCK2, CABLE1, CABLE2, VIDEOBAR; room 5 = hub 5 detected: DOCK1, DOCK2, CABLE1, CABLE2, VIDEOBAR");

    // The article's picture: 8 hubs in a chain, on any laptop.
    [Fact]
    public void OchnoF_EightHubsInAChain() => AssertRows("ochno", WindowsIntel, Pc(Chain(8, Device(Target))),

        "Purple: chain 8 = computer_hub 0 detected: none, the device is outside the computer + hub 8 detected: HUB1, HUB2, HUB3, HUB4, HUB5, HUB6, HUB7, HUB8; room 8 = hub 8 detected: HUB1, HUB2, HUB3, HUB4, HUB5, HUB6, HUB7, HUB8",
        "Purple: chain 8 = computer_hub 0 platforms/windows.yaml intel + hub 8 detected: HUB1, HUB2, HUB3, HUB4, HUB5, HUB6, HUB7, HUB8; room 8 = hub 8 detected: HUB1, HUB2, HUB3, HUB4, HUB5, HUB6, HUB7, HUB8");

    // Extron: the computer's built-in hub and a compound device's hub are 2 of the 5 cascading hubs.
    [Theory]
    [InlineData(0,
        "Green: chain 2 = computer_hub 1 detected: C1 tier limit 6 + hub 1 detected: COMPOUND",
        "Green: chain 2 = computer_hub 1 platforms/macos.yaml apple-silicon + hub 1 detected: COMPOUND")]
    [InlineData(3,
        "Green: chain 5 = computer_hub 1 detected: C1 tier limit 6 + hub 4 detected: HUB1, HUB2, HUB3, COMPOUND",
        "Green: chain 5 = computer_hub 1 platforms/macos.yaml apple-silicon + hub 4 detected: HUB1, HUB2, HUB3, COMPOUND")]
    [InlineData(4,
        "Purple: chain 6 = computer_hub 1 detected: C1 tier limit 6 + hub 5 detected: HUB1, HUB2, HUB3, HUB4, COMPOUND",
        "Purple: chain 6 = computer_hub 1 platforms/macos.yaml apple-silicon + hub 5 detected: HUB1, HUB2, HUB3, HUB4, COMPOUND")]
    public void ExtronCountsTheBuiltInHubAndACompoundDevice(int hubs, string measured, string ticked) =>
        AssertRows("extron", MSeries, Mac(Chain(hubs, Hub("COMPOUND", Device(Target)))), measured, ticked);

    // PureLink: tiers, 4 recommended and 7 at most.
    [Theory]
    [InlineData("windows-intel", 2,
        "Green: tiers 4 = root_hub 1 detected + computer_hub 0 detected: none, the device is outside the computer + hub 2 detected: HUB1, HUB2 + device 1 detected",
        "Green: tiers 4 = root_hub 1 detected + computer_hub 0 platforms/windows.yaml intel, as USB-IF counts it: PureLink does not say + hub 2 detected: HUB1, HUB2 + device 1 detected")]
    [InlineData("windows-intel", 3,
        "Orange: tiers 5 = root_hub 1 detected + computer_hub 0 detected: none, the device is outside the computer + hub 3 detected: HUB1, HUB2, HUB3 + device 1 detected",
        "Orange: tiers 5 = root_hub 1 detected + computer_hub 0 platforms/windows.yaml intel, as USB-IF counts it: PureLink does not say + hub 3 detected: HUB1, HUB2, HUB3 + device 1 detected")]
    [InlineData("windows-intel", 5,
        "Orange: tiers 7 = root_hub 1 detected + computer_hub 0 detected: none, the device is outside the computer + hub 5 detected: HUB1, HUB2, HUB3, HUB4, HUB5 + device 1 detected",
        "Orange: tiers 7 = root_hub 1 detected + computer_hub 0 platforms/windows.yaml intel, as USB-IF counts it: PureLink does not say + hub 5 detected: HUB1, HUB2, HUB3, HUB4, HUB5 + device 1 detected")]
    [InlineData("windows-intel", 6,
        "Purple: tiers 8 = root_hub 1 detected + computer_hub 0 detected: none, the device is outside the computer + hub 6 detected: HUB1, HUB2, HUB3, HUB4, HUB5, HUB6 + device 1 detected",
        "Purple: tiers 8 = root_hub 1 detected + computer_hub 0 platforms/windows.yaml intel, as USB-IF counts it: PureLink does not say + hub 6 detected: HUB1, HUB2, HUB3, HUB4, HUB5, HUB6 + device 1 detected")]
    [InlineData("macos-apple-silicon", 2,
        "Orange: tiers 5 = root_hub 1 detected + computer_hub 1 detected: C1 tier limit 6 + hub 2 detected: HUB1, HUB2 + device 1 detected",
        "Orange: tiers 5 = root_hub 1 detected + computer_hub 1 platforms/macos.yaml apple-silicon, as USB-IF counts it: PureLink does not say + hub 2 detected: HUB1, HUB2 + device 1 detected")]
    [InlineData("macos-apple-silicon", 4,
        "Orange: tiers 7 = root_hub 1 detected + computer_hub 1 detected: C1 tier limit 6 + hub 4 detected: HUB1, HUB2, HUB3, HUB4 + device 1 detected",
        "Orange: tiers 7 = root_hub 1 detected + computer_hub 1 platforms/macos.yaml apple-silicon, as USB-IF counts it: PureLink does not say + hub 4 detected: HUB1, HUB2, HUB3, HUB4 + device 1 detected")]
    [InlineData("macos-apple-silicon", 5,
        "Purple: tiers 8 = root_hub 1 detected + computer_hub 1 detected: C1 tier limit 6 + hub 5 detected: HUB1, HUB2, HUB3, HUB4, HUB5 + device 1 detected",
        "Purple: tiers 8 = root_hub 1 detected + computer_hub 1 platforms/macos.yaml apple-silicon, as USB-IF counts it: PureLink does not say + hub 5 detected: HUB1, HUB2, HUB3, HUB4, HUB5 + device 1 detected")]
    public void PureLinkTiers(string platform, int hubs, string measured, string ticked) =>
        AssertRows("purelink", Db.Platforms[platform], platform.StartsWith("macos", StringComparison.Ordinal) ? Mac(Chain(hubs, Device(Target))) : Pc(Chain(hubs, Device(Target))),
            measured, ticked);

    // Crestron: an active cable of 4, 6 or 10 m on USB 2 and USB 3, on the port of the last of 4 hubs (tier 7 without it).
    [Theory]
    [InlineData(4, false,
        "Green: tiers 7 = root_hub 1 detected + computer_hub 1 detected: C1 tier limit 6 + hub 4 detected: HUB1, HUB2, HUB3, HUB4 + device 1 detected",
        "Green: tiers 7 = root_hub 1 detected + computer_hub 1 platforms/macos.yaml apple-silicon + hub 4 detected: HUB1, HUB2, HUB3, HUB4 + device 1 detected")]
    [InlineData(6, false,
        "Purple: tiers 8 = root_hub 1 detected + computer_hub 1 detected: C1 tier limit 6 + hub 4 detected: HUB1, HUB2, HUB3, HUB4 + cable_length 1 your mark on Port 1 of HUB4: 6 m USB 2 active cable, a tier per 5 m after the first + device 1 detected",
        "Purple: tiers 8 = root_hub 1 detected + computer_hub 1 platforms/macos.yaml apple-silicon + hub 4 detected: HUB1, HUB2, HUB3, HUB4 + cable_length 1 your mark on Port 1 of HUB4: 6 m USB 2 active cable, a tier per 5 m after the first + device 1 detected")]
    [InlineData(10, false,
        "Purple: tiers 8 = root_hub 1 detected + computer_hub 1 detected: C1 tier limit 6 + hub 4 detected: HUB1, HUB2, HUB3, HUB4 + cable_length 1 your mark on Port 1 of HUB4: 10 m USB 2 active cable, a tier per 5 m after the first + device 1 detected",
        "Purple: tiers 8 = root_hub 1 detected + computer_hub 1 platforms/macos.yaml apple-silicon + hub 4 detected: HUB1, HUB2, HUB3, HUB4 + cable_length 1 your mark on Port 1 of HUB4: 10 m USB 2 active cable, a tier per 5 m after the first + device 1 detected")]
    [InlineData(4, true,
        "Purple: tiers 8 = root_hub 1 detected + computer_hub 1 detected: C1 tier limit 6 + hub 4 detected: HUB1, HUB2, HUB3, HUB4 + cable_length 1 your mark on Port 1 of HUB4: 4 m USB 3 active cable, a tier per 3 m after the first + device 1 detected",
        "Purple: tiers 8 = root_hub 1 detected + computer_hub 1 platforms/macos.yaml apple-silicon + hub 4 detected: HUB1, HUB2, HUB3, HUB4 + cable_length 1 your mark on Port 1 of HUB4: 4 m USB 3 active cable, a tier per 3 m after the first + device 1 detected")]
    [InlineData(6, true,
        "Purple: tiers 8 = root_hub 1 detected + computer_hub 1 detected: C1 tier limit 6 + hub 4 detected: HUB1, HUB2, HUB3, HUB4 + cable_length 1 your mark on Port 1 of HUB4: 6 m USB 3 active cable, a tier per 3 m after the first + device 1 detected",
        "Purple: tiers 8 = root_hub 1 detected + computer_hub 1 platforms/macos.yaml apple-silicon + hub 4 detected: HUB1, HUB2, HUB3, HUB4 + cable_length 1 your mark on Port 1 of HUB4: 6 m USB 3 active cable, a tier per 3 m after the first + device 1 detected")]
    [InlineData(10, true,
        "Purple: tiers 10 = root_hub 1 detected + computer_hub 1 detected: C1 tier limit 6 + hub 4 detected: HUB1, HUB2, HUB3, HUB4 + cable_length 3 your mark on Port 1 of HUB4: 10 m USB 3 active cable, a tier per 3 m after the first + device 1 detected",
        "Purple: tiers 10 = root_hub 1 detected + computer_hub 1 platforms/macos.yaml apple-silicon + hub 4 detected: HUB1, HUB2, HUB3, HUB4 + cable_length 3 your mark on Port 1 of HUB4: 10 m USB 3 active cable, a tier per 3 m after the first + device 1 detected")]
    public void CrestronActiveCables(double metres, bool usb3, string measured, string ticked) =>
        AssertRows("crestron", MSeries, Mac(Chain(4, Device(Target))), measured, ticked,
            new Dictionary<string, CableMark> { ["HUB4|port1"] = CableMark.ActiveCable(metres, usb3 ? UsbBus.Usb3 : UsbBus.Usb2) });

    // USB Standard: a chain of 6 hubs.
    [Theory]
    [InlineData("windows-intel",
        "Purple: tiers 8 = root_hub 1 detected + computer_hub 0 detected: none, the device is outside the computer + hub 6 detected: HUB1, HUB2, HUB3, HUB4, HUB5, HUB6 + device 1 detected",
        "Purple: tiers 8 = root_hub 1 detected + computer_hub 0 platforms/windows.yaml intel + hub 6 detected: HUB1, HUB2, HUB3, HUB4, HUB5, HUB6 + device 1 detected")]
    [InlineData("macos-apple-silicon",
        "Purple: tiers 9 = root_hub 1 detected + computer_hub 1 detected: C1 tier limit 6 + hub 6 detected: HUB1, HUB2, HUB3, HUB4, HUB5, HUB6 + device 1 detected",
        "Purple: tiers 9 = root_hub 1 detected + computer_hub 1 platforms/macos.yaml apple-silicon + hub 6 detected: HUB1, HUB2, HUB3, HUB4, HUB5, HUB6 + device 1 detected")]
    public void UsbStandardSixHubs(string platform, string measured, string ticked) =>
        AssertRows("desktop", Db.Platforms[platform], platform.StartsWith("macos", StringComparison.Ordinal) ? Mac(Chain(6, Device(Target))) : Pc(Chain(6, Device(Target))),
            measured, ticked);

    // Fidelity (#540): a philosophy's count never takes the computer's own hubs from evidence its computer_hubs 'use' does
    // not list. Today a ticked system whose value the philosophy does not accept is counted as USB-IF does (#468); #541
    // removes that.
    [Fact(Skip = "fails until #541")]
    public void APhilosophyUsesOnlyTheEvidenceItAccepts()
    {
        var profiles = Db.Platforms.Values.Concat(Db.Computers.Values).ToList();
        var leaks = (
            from guide in Db.Guides.Values
            from profile in profiles.Where(guide.Covers)
            from measure in guide.MeasureDefinitions.Values.Where(measure => measure.Weight(PathElements.ComputerHub) > 0)
            from bus in new UsbBus?[] { null, UsbBus.Usb2, UsbBus.Usb3 }
            let part = RuleJudge.ComputerHub(measure, guide, profile, bus)
            let evidence = part.Origin.StartsWith("computers/", StringComparison.Ordinal) ? "computer"
                : part.Origin.StartsWith("platforms/", StringComparison.Ordinal) ? "chip" : null
            where part.Count != null && evidence != null && !measure.ComputerHubFrom.Contains(evidence)
            select $"{guide.Name} {measure.Id} on {profile.Files[^1]}: {part}").Distinct().ToList();

        Assert.Empty(leaks);
    }
}
