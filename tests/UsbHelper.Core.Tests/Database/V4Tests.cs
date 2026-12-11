using UsbHelper.Core.Database;
using UsbHelper.Core.Detection;
using UsbHelper.Core.Diagnostics;
using UsbHelper.Core.Topology;
using static UsbHelper.Core.Tests.Detection.TestTree;

namespace UsbHelper.Core.Tests.Database;

/// <summary>The v4 format (#327): path elements, guides with measures and quoted rules, requires, computer_hubs.</summary>
public class V4Tests
{
    public const string Base = """
        schema_version: 4
        usb:
          max_tiers: 7
          max_devices_per_controller: 127
        path_elements:
          root_hub: { found_by: "the controller's root hub" }
          computer_hub: { found_by: "computer_hubs in platform and computer files" }
          hub: { found_by: "hubs the operating system reports" }
          marked_hub: { found_by: "the user's mark on a port" }
          cable_length: { found_by: "the user's mark on a port" }
          usb4_router: { found_by: "not measured yet" }
          device: { found_by: "the hub or device itself" }
        device_kinds:
          camera: { usb_class: 14 }
          audio: { usb_class: 1 }
          hid: { usb_class: 3 }
        verification:
          status: verified
        """;

    public const string Windows = """
        name: Windows
        chips:
          intel: { name: Intel, computer_hubs: 0 }
          amd: { name: AMD, computer_hubs: null }
        verification:
          status: verified
        """;

    public const string MacOs = """
        name: macOS
        chips:
          apple-silicon: { name: Apple silicon, computer_hubs: { usb2: 1, usb3: 1 } }
        verification:
          status: verified
        """;

    public const string UsbHelper = """
        name: USB Standard
        selectable: true
        proav: 0
        measures:
          tiers:
            counts: [root_hub, computer_hub, hub, marked_hub, cable_length, device]
        rules:
          - measure: tiers
            max: 7
        """;

    // A manufacturer guide: every rule quoted.
    public const string Room = """
        name: Room
        selectable: true
        proav: 1
        basis: { source: room, quote: "at most four hubs in the room" }
        sources:
          room: { link: "https://example.com/room", title: "Room guide", version: "1.0" }
        measures:
          room:
            counts: [hub, marked_hub]
          chain:
            counts: [computer_hub, hub, marked_hub]
            computer_hub: { from: [computer, chip], unknown: open }
        rules:
          - { measure: room, max: 4, source: room, quote: "at most four hubs in the room" }
          - { measure: chain, max: 5, source: room, quote: "five hubs in a chain" }
          - { measure: chain, bus: usb2, max: 2, source: room, quote: "two on USB 2" }
          - { measure: chain, devices: [audio], max: 1, source: room, quote: "audio on one hub" }
          - { measure: chain, devices: [camera], max: 3, source: room, quote: "cameras on three hubs" }
          - { measure: chain, on: windows/intel, max: 0, recommended: none, source: room, quote: "Intel: no hub" }
        """;

    /// <summary>
    /// <paramref name="files"/> with each dated guide that has no <c>signed off:</c> signed off on its file's date, at
    /// the end so no line moves (#396: every v4 guide file is dated and signed off).
    /// </summary>
    internal static Dictionary<string, string> Signed(IReadOnlyDictionary<string, string> files) =>
        files.ToDictionary(file => file.Key, file =>
            System.Text.RegularExpressions.Regex.Match(file.Key, @"^guides/.+-(\d{4}-\d{2}-\d{2})\.yaml$") is { Success: true } dated
            && !file.Value.Contains("signed off:", StringComparison.Ordinal)
                ? $"{file.Value.TrimEnd('\n')}\nsigned off: {{ by: Test, date: {dated.Groups[1].Value} }}\n"
                : file.Value);

    /// <summary><see cref="HardwareDatabase.LoadV4"/> on <see cref="Signed"/> files.</summary>
    internal static HardwareDatabase LoadV4(IReadOnlyDictionary<string, string> files) => HardwareDatabase.LoadV4(Signed(files));

    private static Dictionary<string, string> Files(params (string File, string Yaml)[] more)
    {
        var files = new Dictionary<string, string>
        {
            ["base.yaml"] = Base,
            ["platforms/windows.yaml"] = Windows,
            ["platforms/macos.yaml"] = MacOs,
            ["guides/usb-helper-2026-01-01.yaml"] = UsbHelper,
            ["guides/room-2026-01-01.yaml"] = Room,
        };
        foreach (var (file, yaml) in more)
        {
            files[file] = yaml;
        }
        return files;
    }

    private static HardwareDatabase Db => LoadV4(Files());

    private static DatabaseError Error(Dictionary<string, string> files) =>
        Assert.Single(Assert.Throws<DatabaseException>(() => LoadV4(files)).Errors);

    private static UsbNode Behind(int hubs, UsbNode device, string prefix = "HUB", int from = 1) =>
        hubs == 0 ? device : Hub($"{prefix}{from}", Behind(hubs - 1, device, prefix, from + 1));

    private static DiagnosticReport Evaluate(string profile, IReadOnlyList<UsbNode> tree, IReadOnlyDictionary<string, CableMark>? marks = null) =>
        DiagnosticEvaluator.Evaluate(tree, Db.Platforms[profile], [], externalDisplays: 0, marks: marks, guide: Db.Guides["room"]);

    private static IReadOnlyList<UsbNode> Chain(int hubs, UsbNode device) => [Controller("C1", Hub("ROOT", Behind(hubs, device)))];

    [Fact]
    public void AV4DatabaseLoadsWithRulesAndComputerHubs()
    {
        var db = Db;

        Assert.Equal(4, db.Format);
        Assert.Equal(6, db.Guides["room"].Rules.Count);
        Assert.Equal(["room", "chain"], db.Guides["room"].Count);
        Assert.Null(db.Guides["room"].Link); // A source's link is not the guide's page.
        Assert.Equal(1L, db.Platforms["macos-apple-silicon"].Find("computer_hubs.usb3")?.Scalar);
        Assert.Same(db, DatabaseFormats.Choose(new Dictionary<int, Func<HardwareDatabase>> { [3] = () => throw new InvalidOperationException(), [4] = () => db }, _ => { }).Database);
    }

    [Fact]
    public void AGuideThatRequiresSomethingUnknownIsSkippedAndTheOthersLoad()
    {
        var db = LoadV4(Files(("guides/future-2026-01-01.yaml", "name: Future\nselectable: true\nproav: 1\nrequires: [laser_link]\nwhatever: 1\n")));

        Assert.True(db.Guides["future"].NeedsNewerApp);
        Assert.Equal(["laser_link"], db.Guides["future"].Unsupported);
        Assert.Equal(6, db.Guides["room"].Rules.Count);
        var report = DiagnosticEvaluator.Evaluate(Chain(5, Device("KEYBOARD")), db.Platforms["windows-amd"], [], externalDisplays: 0, guide: db.Guides["future"]);
        Assert.Contains(report.Findings, finding => finding.Message == "Future needs a newer USB-Helper (laser_link); nothing is judged by it.");
        Assert.Equal(ConnectionStatus.Grey, report.Connections["KEYBOARD"]);
    }

    [Fact]
    public void ARuleWithoutAQuoteInAManufacturerGuideIsAnError()
    {
        var error = Error(Files(("guides/room-2026-01-01.yaml", Room.Replace(", quote: \"five hubs in a chain\"", "", StringComparison.Ordinal))));

        Assert.Equal("guides/room-2026-01-01.yaml", error.File);
        Assert.Equal(15, error.Line);
        Assert.Contains("'source' and 'quote' are required in a manufacturer guide", error.Message, StringComparison.Ordinal);
    }

    // #658: a philosophy may only be stricter than USB: a tier limit above usb.max_tiers (7) is an error with its line.
    [Theory]
    [InlineData("max: 8")]
    [InlineData("recommended: 8, max: 7")]
    public void ATierLimitAboveUsbsMaximumIsAnError(string limits)
    {
        var error = Error(Files(("guides/mine-2026-01-01.yaml",
            $"name: Mine\nselectable: true\nproav: 1\nown: true\nmeasures:\n  tiers: {{ counts: [root_hub, hub, device] }}\nrules:\n  - {{ measure: tiers, {limits} }}\n")));

        Assert.Equal("guides/mine-2026-01-01.yaml", error.File);
        Assert.Equal(8, error.Line);
        Assert.Contains("8 is above USB's maximum: usb.max_tiers (7) in base.yaml", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void DuplicateRuleSelectorsAreAnError()
    {
        var error = Error(Files(("guides/room-2026-01-01.yaml", Room + "\n  - { measure: room, max: 3, source: room, quote: \"three\" }\n")));

        Assert.Contains("the same measure, bus, devices and platforms as the rule on line 14", error.Message, StringComparison.Ordinal);
    }

    // #418: a philosophy may name the operating systems it covers, as a platform or platform/chip; without the field it
    // covers every one.
    [Fact]
    public void APhilosophyCoversOnlyTheOperatingSystemsItNames()
    {
        var db = LoadV4(Files(("guides/room-2026-01-01.yaml",
            Room.Replace("proav: 1\n", "proav: 1\noperating systems: macos, windows/intel\n", StringComparison.Ordinal))));
        var room = db.Guides["room"];

        Assert.Equal(["macos", "windows/intel"], room.OperatingSystems);
        Assert.True(room.Covers(db.Platforms["macos-apple-silicon"]));
        Assert.True(room.Covers(db.Platforms["windows-intel"]));
        Assert.False(room.Covers(db.Platforms["windows-amd"]));
        Assert.Null(Db.Guides["room"].OperatingSystems);
        Assert.True(Db.Guides["room"].Covers(db.Platforms["windows-amd"]));
    }

    // #417: a philosophy's own page is its link; a source's page is not.
    [Theory]
    [InlineData("link: https://example.com/page\n", "https://example.com/page")]
    [InlineData("", null)]
    public void APhilosophysLinkIsItsOwnPage(string link, string? expected)
    {
        var db = LoadV4(Files(("guides/room-2026-01-01.yaml", Room.Replace("proav: 1\n", "proav: 1\n" + link, StringComparison.Ordinal))));

        Assert.Equal(expected, db.Guides["room"].Link?.ToString());
    }

    [Fact]
    public void AWrongLinkIsRejected() => Assert.Contains("Field 'link' must be", Error(Files(("guides/room-2026-01-01.yaml",
        Room.Replace("proav: 1\n", "proav: 1\nlink: page\n", StringComparison.Ordinal)))).Message, StringComparison.Ordinal);

    [Fact]
    public void AnUnknownOperatingSystemIsRejectedWithFileAndLine()
    {
        var error = Error(Files(("guides/room-2026-01-01.yaml",
            Room.Replace("proav: 1\n", "proav: 1\noperating systems: [debian]\n", StringComparison.Ordinal))));

        Assert.Equal("guides/room-2026-01-01.yaml", error.File);
        Assert.True(error.Line > 0);
        Assert.Contains("'debian', which is not a platform or platform/chip", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("measure: room,", "measure: rooms,", "'measure' must be one of")]
    [InlineData("counts: [hub, marked_hub]", "counts: [hub, wormhole]", "unknown path element 'wormhole'")]
    [InlineData("devices: [audio]", "devices: [printer]", "unknown device kind 'printer'")]
    public void UnknownMeasuresElementsAndKindsAreRejectedWithFileAndLine(string from, string to, string message)
    {
        var error = Error(Files(("guides/room-2026-01-01.yaml", Room.Replace(from, to, StringComparison.Ordinal))));

        Assert.Equal("guides/room-2026-01-01.yaml", error.File);
        Assert.True(error.Line > 0);
        Assert.Contains(message, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AV4ChipMustSetComputerHubs()
    {
        var error = Error(Files(("platforms/windows.yaml", Windows.Replace(", computer_hubs: null", "", StringComparison.Ordinal))));

        Assert.Contains("must set 'computer_hubs'", error.Message, StringComparison.Ordinal);
    }

    // room counts only the hubs in the room: external and marked, not the computer's own.
    [Fact]
    public void TheRoomMeasureCountsHubsAndMarkedHubsOnly()
    {
        var tree = Chain(3, Device("SPEAKER"));

        var within = Evaluate("macos-apple-silicon", tree, new Dictionary<string, CableMark> { ["HUB3|port1"] = CableMark.OfHubs(1) });
        var over = Evaluate("macos-apple-silicon", tree, new Dictionary<string, CableMark> { ["HUB3|port1"] = CableMark.OfHubs(2) });

        Assert.DoesNotContain(within.Findings, finding => finding.Message.StartsWith("Room: Hubs in the room", StringComparison.Ordinal));
        var room = Assert.Single(over.Findings, finding => finding.Message.StartsWith("Room: Hubs in the room", StringComparison.Ordinal));
        Assert.Equal("Room: Hubs in the room 5, limit 4. \"at most four hubs in the room\" (Room guide, 1.0)", room.Message);
        Assert.Equal([new CountPart(PathElements.Hub, 3, "detected: HUB1, HUB2, HUB3"), new CountPart(PathElements.MarkedHub, 2, "your mark on Port 1 of HUB3")], room.CountParts);
    }

    // The usb2 rule applies only on USB 2: three hubs exceed it there; on USB 3 only the general chain rule (5) applies.
    [Fact]
    public void ABusRuleAppliesOnlyOnItsBus()
    {
        var tree = new[] { Controller("C1", RootWithBuses("ROOT", Behind(2, Device("USB2DEV"), "TWO"), Behind(2, Device("USB3DEV"), "THREE"))) };

        var report = Evaluate("macos-apple-silicon", tree);

        Assert.Equal(ConnectionStatus.Purple, report.Connections["USB2DEV"]);
        Assert.Equal(ConnectionStatus.Green, report.Connections["USB3DEV"]);
        Assert.Contains(report.Findings, finding => finding.SubjectId == "USB2DEV" && finding.Message.StartsWith("Room: Hub chain 3, limit 2.", StringComparison.Ordinal));
    }

    [Fact]
    public void AnAudioRuleAppliesToAudioDevices()
    {
        var audio = Device("SPEAKER") with { DeviceKind = UsbDeviceKind.Audio };

        Assert.Equal(ConnectionStatus.Purple, Evaluate("macos-apple-silicon", Chain(1, audio)).Connections["SPEAKER"]);
        Assert.Equal(ConnectionStatus.Green, Evaluate("macos-apple-silicon", Chain(1, Device("KEYBOARD"))).Connections["KEYBOARD"]);
    }

    // A webcam with a microphone is a camera and an audio device: both rules apply, and the stricter (audio) wins. Over
    // both, only the stricter is told (#742).
    [Fact]
    public void AWebcamWithAMicrophoneIsJudgedAsBoth()
    {
        var webcam = Device("WEBCAM") with { DeviceKind = UsbDeviceKind.CameraAndAudio };

        var report = Evaluate("macos-apple-silicon", Chain(2, webcam));

        Assert.Equal(ConnectionStatus.Purple, report.Connections["WEBCAM"]);
        Assert.Contains(report.Findings, finding => finding.SubjectId == "WEBCAM" && finding.Message.Contains("\"audio on one hub\"", StringComparison.Ordinal));
        Assert.DoesNotContain(report.Findings, finding => finding.SubjectId == "WEBCAM" && finding.Message.Contains("\"cameras on three hubs\"", StringComparison.Ordinal));
        var overBoth = Evaluate("macos-apple-silicon", Chain(3, webcam)).Findings.Where(finding => finding.SubjectId == "WEBCAM").ToList();
        Assert.Contains("\"audio on one hub\"", Assert.Single(overBoth).Message, StringComparison.Ordinal);
    }

    // on: windows/intel applies on Windows Intel only. Windows AMD's computer_hubs is unknown, so its chain is open. The
    // bus is not reported here, so the USB 2 rule applies as well: the strictest result wins, and only it is told (#742).
    [Fact]
    public void AnOnRuleAppliesOnItsPlatformAndChipOnly()
    {
        Assert.Equal(ConnectionStatus.Purple, Evaluate("windows-intel", Chain(1, Device("KEYBOARD"))).Connections["KEYBOARD"]);
        Assert.Equal(ConnectionStatus.Grey, Evaluate("windows-amd", Chain(1, Device("KEYBOARD"))).Connections["KEYBOARD"]);
        var over = Evaluate("windows-amd", Chain(6, Device("KEYBOARD")));
        var finding = Assert.Single(over.Findings, finding => finding.SubjectId == "KEYBOARD" && finding.Message.Contains(", limit 2.", StringComparison.Ordinal));
        Assert.StartsWith("Room: Hub chain at least 6, limit 2. \"two on USB 2\"", finding.Message, StringComparison.Ordinal);
        Assert.Equal(new CountPart(PathElements.ComputerHub, null, "platforms/windows.yaml amd: unknown"), finding.CountParts[0]);
    }

    // #659 (replacing #541): a measure that lists only some evidence still takes the chip's value, a hardware fact: an
    // M-series Mac's own hub makes the chain 7.
    [Fact]
    public void AMeasureThatListsOnlySomeEvidenceStillTakesTheChip()
    {
        var db = LoadV4(Files(("guides/room-2026-01-01.yaml", Room.Replace("from: [computer, chip]", "from: [computer]", StringComparison.Ordinal))));

        var report = DiagnosticEvaluator.Evaluate(Chain(6, Device("KEYBOARD")), db.Platforms["macos-apple-silicon"], [], externalDisplays: 0, guide: db.Guides["room"]);

        var finding = Assert.Single(report.Findings, finding => finding.SubjectId == "KEYBOARD" && finding.Message.Contains(", limit 2.", StringComparison.Ordinal));
        Assert.StartsWith("Room: Hub chain 7, limit 2. The computer's own hub adds 1. \"two on USB 2\"", finding.Message, StringComparison.Ordinal);
        Assert.Equal(new CountPart(PathElements.ComputerHub, 1, "platforms/macos.yaml apple-silicon"), finding.CountParts[0]);
    }

    // own: true marks the owner's own numbers: a ProAV guide without quotes.
    [Fact]
    public void AnOwnGuideNeedsNoQuotes()
    {
        var db = LoadV4(Files(("guides/mine-2026-01-01.yaml", "name: Mine\nselectable: true\nproav: 1\nown: true\nmeasures:\n  tiers: { counts: [root_hub, hub, device] }\nrules:\n  - { measure: tiers, max: 6 }\n")));

        Assert.Single(db.Guides["mine"].Rules);
    }

    // #276: a kind selected by hand is judged like a reported one: an unknown device on tier 4 is within "tiers max 7", and
    // the same device selected as a camera is over the camera's "max 3". Removal is tested on the main view model.
    [Fact]
    public void AKindSelectedByHandIsJudgedByTheStricterRule()
    {
        var guide = "name: Cams\nselectable: true\nproav: 0\nmeasures:\n  tiers: { counts: [root_hub, hub, device] }\n"
            + "rules:\n  - { measure: tiers, max: 7 }\n  - { measure: tiers, devices: [camera], max: 3 }\n";
        var db = LoadV4(Files(("guides/cams-2026-01-01.yaml", guide)));
        ConnectionStatus With(UsbNode camera) => DiagnosticEvaluator.Evaluate(Chain(2, camera), db.Platforms["windows-intel"], [],
            externalDisplays: 0, guide: db.Guides["cams"]).Connections["CAM"];
        var unknown = Device("CAM") with { DeviceKind = UsbDeviceKind.Unknown };

        Assert.Equal(ConnectionStatus.Green, With(unknown));
        Assert.NotEqual(ConnectionStatus.Green, With(unknown with { DeviceKind = UsbDeviceKind.Camera, KindByUser = true }));
    }

    // #367: MST is a fact about the computer, in the OS file: the operating system's value, and a chip's own where it differs.
    [Fact]
    public void MstIsReadFromTheOsFilePerChip()
    {
        var windows = Windows.Replace("  amd: { name: AMD, computer_hubs: null }", "  amd: { name: AMD, computer_hubs: null, displays: { mst: false } }",
            StringComparison.Ordinal).Replace("chips:", "displays: { mst: true }\nchips:", StringComparison.Ordinal);
        var db = LoadV4(Files(("platforms/windows.yaml", windows)));

        Assert.Equal(true, db.Platforms["windows-intel"].Find("displays.mst")!.Scalar);
        Assert.Equal(false, db.Platforms["windows-amd"].Find("displays.mst")!.Scalar);
    }

    // #367: a philosophy holds only its own rules; a computer fact in it is a load error with the file and line.
    [Theory]
    [InlineData("mst: 1")]
    [InlineData("computer_hubs: 1")]
    [InlineData("platforms:\n  windows:\n    mst: 1")]
    public void AComputerFactInAPhilosophyIsRejected(string fact)
    {
        var error = Error(Files(("guides/room-2026-01-01.yaml", Room + "\n" + fact + "\n")));

        Assert.Equal("guides/room-2026-01-01.yaml", error.File);
        Assert.True(error.Line > 0);
        Assert.Contains("is a fact about the computer", error.Message, StringComparison.Ordinal);
    }

    // #367 review: the OS file's MST reaches the display check (a guide can no longer state one); the OS file is verified, so
    // the warning has no "unverified" note.
    [Fact]
    public void TheOsFilesMstDecidesTheNoMstWarning()
    {
        var windows = Windows.Replace("  amd: { name: AMD, computer_hubs: null }", "  amd: { name: AMD, computer_hubs: null, displays: { mst: false } }",
            StringComparison.Ordinal);
        var db = LoadV4(Files(("platforms/windows.yaml", windows)));
        DisplayMonitor[] monitors = [new("L", "Left", MonitorOutput.DisplayPort), new("R", "Right", MonitorOutput.DisplayPort)];

        var report = DiagnosticEvaluator.Evaluate([Controller("C1", Hub("ROOT", Device("MOUSE")))], db.Platforms["windows-amd"], [], 2,
            monitors: monitors, guide: db.Guides["room"]);

        var warning = Assert.Single(report.Findings, finding => finding.SubjectId == "R");
        Assert.StartsWith("⚠ No MST on ", warning.Message, StringComparison.Ordinal);
        Assert.EndsWith("this display is duplicated. Use a second USB-C port or DisplayLink to extend it.", warning.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(report.Findings, finding => finding.SubjectId == "L");
    }

    // usb4_router is not measured yet (#332): a measure that counts it is "at least", never 0.
    [Fact]
    public void AMeasureThatCountsUsb4RoutersIsAtLeast()
    {
        var routers = "name: Routers\nselectable: true\nproav: 0\nmeasures:\n  routers: { counts: [usb4_router, hub] }\nrules:\n  - { measure: routers, max: 5 }\n";
        var db = LoadV4(Files(("guides/routers-2026-01-01.yaml", routers)));
        DiagnosticReport With(int hubs) =>
            DiagnosticEvaluator.Evaluate(Chain(hubs, Device("KEYBOARD")), db.Platforms["windows-intel"], [], externalDisplays: 0, guide: db.Guides["routers"]);

        Assert.Equal(ConnectionStatus.Grey, With(5).Connections["KEYBOARD"]);
        var over = Assert.Single(With(6).Findings, finding => finding.SubjectId == "KEYBOARD" && finding.Kind == FactKind.PredictedRisk && !IsUsbMaximum(finding));
        Assert.StartsWith("Routers: USB4 routers at least 6, limit 5.", over.Message, StringComparison.Ordinal);
        Assert.Contains(new CountPart(PathElements.Usb4Router, null, "not measured yet (#267)"), over.CountParts);
    }

    // Routers read on the USB4 link (#332): judged only by a measure that counts them; the hubs still count only as hubs.
    [Fact]
    public void DetectedUsb4RoutersAreJudgedOnlyWhereAMeasureCountsThem()
    {
        var routers = "name: Routers\nselectable: true\nproav: 0\nmeasures:\n  routers: { counts: [usb4_router] }\n  chain: { counts: [hub] }\n"
            + "rules:\n  - { measure: routers, max: 5 }\n  - { measure: chain, max: 2 }\n";
        var db = LoadV4(Files(("guides/routers-2026-01-01.yaml", routers)));
        DiagnosticReport With(int depth) => DiagnosticEvaluator.Evaluate(
            [Chain(2, Device("KEYBOARD"))[0] with { Usb4Routers = depth, Usb4Link = "thunderboltusb4_bus_0: PS9010" }],
            db.Platforms["macos-apple-silicon"], [], externalDisplays: 0, guide: db.Guides["routers"]);

        // A dock (one router) with its two hubs: within both limits, the hubs not counted as routers or the other way.
        Assert.Equal(ConnectionStatus.Green, With(1).Connections["KEYBOARD"]);
        var over = Assert.Single(With(6).Findings, finding => finding.SubjectId == "KEYBOARD" && finding.Kind == FactKind.PredictedRisk && !IsUsbMaximum(finding));
        Assert.StartsWith("Routers: USB4 routers 6, limit 5.", over.Message, StringComparison.Ordinal);
        Assert.Contains(new CountPart(PathElements.Usb4Router, 6, "detected: thunderboltusb4_bus_0: PS9010"), over.CountParts);
        Assert.DoesNotContain(over.CountParts, part => part.Element == PathElements.Hub);
    }

    // A guide that accepts hubs the system reports inside the computer (#330).
    private const string Detected = "name: Detected\nselectable: true\nproav: 0\nmeasures:\n  chain:\n    counts: [computer_hub, hub, marked_hub]\n"
        + "    computer_hub: { from: [detected, computer, chip], unknown: open }\nrules:\n  - { measure: chain, max: 5 }\n";

    private static CountPart ComputerHubOf(string profile, IReadOnlyList<UsbNode> tree, string id)
    {
        var db = LoadV4(Files(("guides/detected-2026-01-01.yaml", Detected)));
        var guide = db.Guides["detected"];
        var path = TopologyCounts.Paths(tree)[id];
        return RuleJudge.Parts(guide.MeasureDefinitions["chain"], guide, db.Platforms[profile], path, null, measured: true)[0];
    }

    // Windows: an internal hub on a root port that is not user-connectable, with an external port behind it.
    private static IReadOnlyList<UsbNode> InternalHubTree => [Controller("C1",
        Hub("ROOT", Hub("INTERNAL", Device("KEYBOARD"), Device("WEBCAM")).Connectable(true, false), Device("MOUSE")).Connectable(false, true))];

    [Fact]
    public void AnInternalHubInFrontOfAnExternalPortIsADetectedComputerHub()
    {
        Assert.Equal(new CountPart(PathElements.ComputerHub, 1, "detected: INTERNAL"), ComputerHubOf("windows-intel", InternalHubTree, "KEYBOARD"));
        // The detected hub takes the place of the database value: an M-series Mac's 1 is not added to it.
        Assert.Equal(new CountPart(PathElements.ComputerHub, 1, "detected: INTERNAL"), ComputerHubOf("macos-apple-silicon", InternalHubTree, "KEYBOARD"));
        // It is a computer hub, not an external hub.
        Assert.Empty(TopologyCounts.Paths(InternalHubTree)["KEYBOARD"].Hubs);
    }

    // macOS (#330): an M1 Max controller has tier limit 6 and shows no internal hub; the hidden hub is counted once, as
    // detected, in place of the chip's value of 1, not as 2.
    private static IReadOnlyList<UsbNode> LimitedControllerTree => [Controller("C1", Hub("ROOT", Device("KEYBOARD"))) with { Name = "AppleT6000USBXHCI", TierLimit = 6 }];

    [Fact]
    public void AControllerTierLimitBelowSevenIsADetectedComputerHubCountedOnce()
    {
        Assert.Equal(new CountPart(PathElements.ComputerHub, 1, "detected: AppleT6000USBXHCI tier limit 6"),
            ComputerHubOf("macos-apple-silicon", LimitedControllerTree, "KEYBOARD"));
        Assert.Empty(TopologyCounts.Paths(LimitedControllerTree)["KEYBOARD"].Hubs);
        // Limit 7, or none: nothing hidden, so the database value applies.
        Assert.Empty(TopologyCounts.Paths([LimitedControllerTree[0] with { TierLimit = 7 }])["KEYBOARD"].ComputerHubs);
        Assert.Empty(TopologyCounts.Paths([LimitedControllerTree[0] with { TierLimit = null }])["KEYBOARD"].ComputerHubs);
    }

    // Windows (#330, the owner's Asus on #267): InLocalMachineContainer says which nodes are in the PC. No PC with an
    // internal hub is recorded, so this one is synthetic: an internal hub on a user-connectable port, and behind it an
    // external keyboard. It is a detected computer hub, counted once, in place of the database value.
    private static IReadOnlyList<UsbNode> LocalHubTree => [Controller("C1", Hub("ROOT",
        Hub("INTERNAL", Device("KEYBOARD") with { InLocalMachine = false }, Device("WEBCAM") with { InLocalMachine = true }) with { InLocalMachine = true }))];

    [Fact]
    public void AHubInTheComputersOwnContainerIsADetectedComputerHub()
    {
        Assert.Equal(new CountPart(PathElements.ComputerHub, 1, "detected: INTERNAL"), ComputerHubOf("windows-intel", LocalHubTree, "KEYBOARD"));
        Assert.Equal(new CountPart(PathElements.ComputerHub, 1, "detected: INTERNAL"), ComputerHubOf("macos-apple-silicon", LocalHubTree, "KEYBOARD"));
        Assert.Empty(TopologyCounts.Paths(LocalHubTree)["KEYBOARD"].Hubs);
        Assert.Empty(TopologyCounts.Paths(LocalHubTree)["WEBCAM"].ComputerHubs); // A built-in device: no computer hub in front.
    }

    // The Asus dock: its hubs and the device behind are outside the PC, on the root hub's own port. The computer hubs in
    // front of them were all seen, so the count is a detected 0, not the database's value.
    private static IReadOnlyList<UsbNode> OutsideTree => [Controller("C1", Hub("ROOT",
        Hub("DOCK2", Hub("GENESYS2", Device("WPP20") with { InLocalMachine = false }) with { InLocalMachine = false }) with { InLocalMachine = false }))];

    [Fact]
    public void ADeviceOutsideTheComputerOnItsOwnPortHasADetectedZero()
    {
        var zero = new CountPart(PathElements.ComputerHub, 0, "detected: none, the device is outside the computer");
        Assert.Equal(zero, ComputerHubOf("windows-intel", OutsideTree, "WPP20"));
        Assert.Equal(zero, ComputerHubOf("macos-apple-silicon", OutsideTree, "WPP20")); // Even where the chip says 1.
        Assert.Equal(["DOCK2", "GENESYS2"], TopologyCounts.Paths(OutsideTree)["WPP20"].Hubs);
        // Without the reading (a Mac, or an older Windows), the database value applies as before.
        Assert.False(TopologyCounts.Paths(Chain(2, Device("KEYBOARD")))["KEYBOARD"].ComputerHubsMeasured);
    }

    // When an internal port has a device outside the PC on it, the container reading wins: it describes the device.
    // And the v3 "possibly built in" finding follows the same readings.
    [Fact]
    public void TheContainerReadingWinsOverAnInternalPort()
    {
        IReadOnlyList<UsbNode> tree = [Controller("C1", Hub("ROOT",
            Hub("DOCK", Device("KEYBOARD") with { InLocalMachine = false }) with { InLocalMachine = false }).Connectable(false))];

        Assert.Equal(["DOCK"], TopologyCounts.Paths(tree)["KEYBOARD"].Hubs);
        Assert.True(TopologyCounts.Paths(tree)["KEYBOARD"].ComputerHubsMeasured);
        Assert.Empty(TopologyCounts.PossiblyBuiltIn(OutsideTree)); // Known to be outside.
        Assert.Empty(TopologyCounts.PossiblyBuiltIn(LocalHubTree)); // Known to be inside.
    }

    // An internal hub that serves only a built-in webcam, next to an external port on the root hub.
    private static IReadOnlyList<UsbNode> WebcamOnlyTree => [Controller("C1",
        Hub("ROOT", Hub("INTERNAL", Device("WEBCAM")).Connectable(false), Device("KEYBOARD")).Connectable(false, true))];

    [Fact]
    public void AnInternalHubThatServesOnlyAWebcamIsNotADetectedComputerHub()
    {
        Assert.Empty(TopologyCounts.Paths(WebcamOnlyTree)["WEBCAM"].ComputerHubs);
        Assert.Empty(TopologyCounts.Paths(WebcamOnlyTree)["KEYBOARD"].ComputerHubs);
        Assert.Equal(BuiltIn, ComputerHubOf("windows-intel", WebcamOnlyTree, "WEBCAM"));
        Assert.Equal(new CountPart(PathElements.ComputerHub, 0, "platforms/windows.yaml intel"), ComputerHubOf("windows-intel", WebcamOnlyTree, "KEYBOARD"));
    }

    // A built-in device behind it (a webcam on an internal port) is measured as built in; a device on the root's own port
    // of unknown kind gets the database value.
    [Fact]
    public void AnInternalHubWithoutAnExternalPortBehindItIsNotCounted()
    {
        Assert.Equal(BuiltIn, ComputerHubOf("windows-intel", InternalHubTree, "WEBCAM"));
        Assert.Equal(new CountPart(PathElements.ComputerHub, 0, "platforms/windows.yaml intel"), ComputerHubOf("windows-intel", InternalHubTree, "MOUSE"));
    }

    private static readonly CountPart BuiltIn = new(PathElements.ComputerHub, 0, "detected: none, built into the computer");

    // The HP EliteBook on #399: the camera sits on the root hub, in the computer's own container, and no port says whether
    // it is user-connectable. Its computer hubs are measured, 0, not the database's unknown.
    [Fact]
    public void ABuiltInDeviceHasADetectedZero()
    {
        IReadOnlyList<UsbNode> tree = [Controller("C1", Hub("ROOT", Device("CAMERA") with { InLocalMachine = true }))];

        Assert.True(TopologyCounts.Paths(tree)["CAMERA"].ComputerHubsMeasured);
        Assert.Equal(BuiltIn, ComputerHubOf("windows-amd", tree, "CAMERA"));
    }

    // #468 (replacing #399): a ticked system never borrows what this computer measures. With no value of its own, from
    // its computer file or chip, it is grey with one note, and nothing on it is judged by the guide.
    [Theory]
    [InlineData("WPP20")]
    [InlineData("KEYBOARD")]
    public void ATickedSystemWithNoComputerHubValueIsGreyAndNotJudged(string id)
    {
        var db = LoadV4(Files(("guides/detected-2026-01-01.yaml", Detected.Replace("unknown: open", "unknown: detected", StringComparison.Ordinal))));
        var guide = db.Guides["detected"];
        var tree = id == "WPP20" ? OutsideTree : Chain(5, Device("KEYBOARD")); // Within USB's 7 tiers (#658).

        var part = RuleJudge.Parts(guide.MeasureDefinitions["chain"], guide, db.Platforms["windows-amd"], TopologyCounts.Paths(tree)[id], null, measured: false)[0];
        var report = DiagnosticEvaluator.Evaluate(tree, db.Platforms["windows-amd"], [], externalDisplays: 0, guide: guide, measured: false);

        Assert.Equal(new CountPart(PathElements.ComputerHub, null, "platforms/windows.yaml amd: unknown"), part);
        Assert.Equal(ConnectionStatus.Grey, report.Connections[id]);
        Assert.Contains(report.Findings, finding => finding.Kind == FactKind.Unknown
            && finding.Message == "OS and/or chip is not defined in the Detected philosophy. Stability is not judged on this philosophy.");
        Assert.DoesNotContain(report.Findings, finding => finding.Kind == FactKind.PredictedRisk);
        // A known value still comes from the database, and is judged.
        Assert.Equal(new CountPart(PathElements.ComputerHub, 0, "platforms/windows.yaml intel"),
            RuleJudge.Parts(guide.MeasureDefinitions["chain"], guide, db.Platforms["windows-intel"], TopologyCounts.Paths(tree)[id], null, measured: false)[0]);
    }

    // #468: an operating system or chip the philosophy does not cover is grey with the same note, also this computer.
    [Fact]
    public void ASystemThePhilosophyDoesNotCoverIsGreyAndNotJudged()
    {
        var onlyMac = Detected.Replace("proav: 0\n", "proav: 0\noperating systems: macos\n", StringComparison.Ordinal);
        var db = LoadV4(Files(("guides/detected-2026-01-01.yaml", onlyMac)));

        var report = DiagnosticEvaluator.Evaluate(Chain(5, Device("KEYBOARD")), db.Platforms["windows-intel"], [], externalDisplays: 0, guide: db.Guides["detected"]);

        Assert.Equal(ConnectionStatus.Grey, report.Connections["KEYBOARD"]);
        Assert.Contains(report.Findings, finding => finding.Message == RuleJudge.NotDefinedText(db.Guides["detected"]));
        Assert.DoesNotContain(report.Findings, finding => finding.Kind == FactKind.PredictedRisk);
        Assert.True(report.NotDefined);
    }

    // #468: a system the philosophy does not define is still coloured by what happens: a reconnect is orange (#543), a
    // reported problem purple, a disconnected device red.
    [Fact]
    public void ASystemThePhilosophyDoesNotDefineIsStillColouredByWhatHappens()
    {
        var onlyMac = Detected.Replace("proav: 0\n", "proav: 0\noperating systems: macos\n", StringComparison.Ordinal);
        var db = LoadV4(Files(("guides/detected-2026-01-01.yaml", onlyMac)));
        var windows = db.Platforms["windows-intel"];
        UsbNode[] tree = [Controller("C1", Hub("ROOT", Device("KEYBOARD"), Device("MOUSE") with { Problem = "Device descriptor request failed." }))];
        var gone = new MissingDevice(Device("CAMERA"), "ROOT|port3", "Port 3", ["C1", "ROOT"]);

        var report = DiagnosticEvaluator.Evaluate(tree, windows, [gone], externalDisplays: 0, reconnected: ["KEYBOARD"], guide: db.Guides["detected"]);

        Assert.True(report.NotDefined);
        Assert.Equal(ConnectionStatus.Orange, report.Connections["KEYBOARD"]);
        Assert.Equal(ConnectionStatus.Purple, report.Connections["MOUSE"]);
        Assert.Equal(ConnectionStatus.Red, report.Connections["CAMERA"]);
    }

    // "unknown: detected" without "detected" evidence would quietly be "open": the database says so instead (#399).
    [Fact]
    public void UnknownDetectedNeedsDetectedEvidence()
    {
        var error = Error(Files(("guides/room-2026-01-01.yaml", Room.Replace("unknown: open", "unknown: detected", StringComparison.Ordinal))));

        Assert.Equal("guides/room-2026-01-01.yaml", error.File);
        Assert.Contains("computer_hub 'unknown: detected' needs 'detected' in 'from'.", error.Message, StringComparison.Ordinal);
    }

    // HasLimit (#399): the guide has a number for the profile, so grey means a count is incomplete, not "no limit".
    [Fact]
    public void AReportSaysWhetherTheGuideHasALimitForItsProfile()
    {
        var onlyMac = Detected.Replace("  - { measure: chain, max: 5 }", "  - { measure: chain, on: [macos], max: 5 }", StringComparison.Ordinal);
        var db = LoadV4(Files(("guides/detected-2026-01-01.yaml", Detected), ("guides/onlymac-2026-01-01.yaml", onlyMac.Replace("name: Detected", "name: Only Mac", StringComparison.Ordinal))));
        var tree = Chain(1, Device("KEYBOARD"));

        var withLimit = DiagnosticEvaluator.Evaluate(tree, db.Platforms["windows-amd"], [], externalDisplays: 0, guide: db.Guides["detected"]);
        var without = DiagnosticEvaluator.Evaluate(tree, db.Platforms["windows-amd"], [], externalDisplays: 0, guide: db.Guides["onlymac"]);

        Assert.Equal((ConnectionStatus.Grey, true), (withLimit.Overall, withLimit.HasLimit));
        Assert.Equal((ConnectionStatus.Grey, false), (without.Overall, without.HasLimit));
    }

    // A guide's number for an unknown computer_hub is used, with the guide as its origin.
    [Fact]
    public void AnAssumedComputerHubComesFromTheGuide()
    {
        var db = LoadV4(Files(("guides/room-2026-01-01.yaml", Room.Replace("unknown: open", "unknown: 1", StringComparison.Ordinal))));

        var report = DiagnosticEvaluator.Evaluate(Chain(5, Device("KEYBOARD")), db.Platforms["windows-amd"], [], externalDisplays: 0, guide: db.Guides["room"]);

        var finding = Assert.Single(report.Findings, finding => finding.SubjectId == "KEYBOARD" && finding.Message.Contains(", limit 2.", StringComparison.Ordinal));
        Assert.StartsWith("Room: Hub chain 6, limit 2. The computer's own hub adds 1. \"two on USB 2\"", finding.Message, StringComparison.Ordinal);
        Assert.Equal(new CountPart(PathElements.ComputerHub, 1, "guides/room-2026-01-01.yaml:12 when unknown"), finding.CountParts[0]);
    }

    // #658: USB's own maximum is its own finding; these tests look at the philosophy's.
    private static bool IsUsbMaximum(Finding finding) => finding.Message.StartsWith("USB-IF: ", StringComparison.Ordinal);
}
