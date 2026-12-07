using UsbHelper.Core.Database;
using UsbHelper.Core.Detection;
using UsbHelper.Core.Diagnostics;
using UsbHelper.Core.Topology;
using static UsbHelper.Core.Tests.Detection.TestTree;

namespace UsbHelper.Core.Tests.Database;

/// <summary>Each v4 guide counts and limits exactly what its newest source says (#329), through the real database.</summary>
public class RealGuidesV4Tests
{
    private static readonly HardwareDatabase Db = HardwareDatabase.LoadV4(
        Directory.EnumerateFiles(RealDatabaseV4Tests.Folder(), "*.yaml", SearchOption.AllDirectories)
            .ToDictionary(path => Path.GetRelativePath(RealDatabaseV4Tests.Folder(), path).Replace('\\', '/'), File.ReadAllText));


    private static ResolvedProfile M1Max => Db.Computers.Values.Single(profile => profile.Files[^1].Contains("macbookpro18-2", StringComparison.Ordinal));

    private static UsbNode Behind(int hubs, UsbNode device, int from = 1) => hubs == 0 ? device : Hub($"HUB{from}", Behind(hubs - 1, device, from + 1));

    private static DiagnosticReport Evaluate(ResolvedProfile profile, string guide, int hubs, UsbNode? device = null) =>
        DiagnosticEvaluator.Evaluate([Controller("C1", Hub("ROOT", Behind(hubs, device ?? Device("KEYBOARD"))))], profile, [], externalDisplays: 0, guide: Db.Guides[guide]);

    private static ConnectionStatus Status(ResolvedProfile profile, string guide, int hubs, UsbNode? device = null) =>
        Evaluate(profile, guide, hubs, device).Connections[(device ?? Device("KEYBOARD")).Id];

    [Fact]
    public void OchnoCountsTheChainAndTheRoom()
    {
        var mSeries = Db.Platforms["macos-apple-silicon"];
        Assert.Equal(ConnectionStatus.Green, Status(mSeries, "ochno", 4));
        Assert.Equal(ConnectionStatus.Purple, Status(mSeries, "ochno", 5));

        // Windows Intel has no hub of its own (or, in an older database, an unknown count): the chain is (at least) 5, within its limit, and the room is 5, over 4.
        var windows = Evaluate(Db.Platforms["windows-intel"], "ochno", 5);
        Assert.Equal(ConnectionStatus.Purple, windows.Connections["KEYBOARD"]);
        Assert.Contains(windows.Findings, finding => finding.SubjectId == "KEYBOARD" && finding.Message.StartsWith("Ochno: room 5 exceeds the maximum 4.", StringComparison.Ordinal));
        Assert.DoesNotContain(windows.Findings, finding => finding.SubjectId == "KEYBOARD" && finding.Message.StartsWith("Ochno: chain", StringComparison.Ordinal));
    }

    [Fact]
    public void ExtronCountsFiveCascadingHubs()
    {
        Assert.Equal(ConnectionStatus.Green, Status(Db.Platforms["macos-apple-silicon"], "extron", 4));
        Assert.Equal(ConnectionStatus.Purple, Status(Db.Platforms["macos-apple-silicon"], "extron", 5));
    }

    // An unknown computer: Crestron assumes one hub, so a device behind 4 external hubs is on tier 7.
    [Fact]
    public void CrestronAssumesOneHubWhenTheComputerIsUnknown()
    {
        Assert.Equal(ConnectionStatus.Green, Status(Db.Platforms["macos-a-series"], "crestron", 4));
        var over = Evaluate(Db.Platforms["macos-a-series"], "crestron", 5);
        Assert.Contains(over.Findings, finding => finding.SubjectId == "KEYBOARD" && finding.Message.StartsWith("Crestron: tiers 8 exceeds the maximum 7.", StringComparison.Ordinal));
    }

    // A camera on tier 5 is over PureLink's recommendation, not its maximum; there is no camera rule. A chip value is
    // not evidence PureLink accepts, so an M1 Max MacBook Pro without a model value is grey and not judged (#541).
    [Fact]
    public void PureLinkRecommendsFourTiersAndUsesOnlyTheEvidenceItAccepts()
    {
        var camera = Device("CAMERA") with { DeviceKind = UsbDeviceKind.Camera };
        Assert.Equal(ConnectionStatus.Orange, Status(Db.Platforms["windows-intel"], "purelink", 3, camera));

        var m1Max = DiagnosticEvaluator.Evaluate([Controller("C1", Hub("ROOT", Behind(3, Device("KEYBOARD"))))], M1Max, [], externalDisplays: 0,
            guide: Db.Guides["purelink"], measured: false);
        Assert.Equal(ConnectionStatus.Grey, m1Max.Connections["KEYBOARD"]);
        Assert.Contains(m1Max.Findings, finding => finding.Message == RuleJudge.NotDefinedText(Db.Guides["purelink"]));
    }

    // A camera with audio matches both the cameras and the audio limit; the same warning is shown once (#528).
    [Fact]
    public void ACameraWithAudioGetsTheSameWarningOnce()
    {
        var webcam = Device("WEBCAM") with { DeviceKind = UsbDeviceKind.CameraAndAudio };
        var result = Evaluate(Db.Platforms["macos-apple-silicon"], "usb-helper", 1, webcam);
        Assert.Single(result.Findings, finding => finding.SubjectId == "WEBCAM"
            && finding.Message.StartsWith("USB-Helper: tiers 4 exceeds the recommended 3.", StringComparison.Ordinal));
    }

    // An active cable with a length (#331): Crestron's first 5 m (USB 2) or 3 m (USB 3) are free, then a tier per 5 m or 3 m.
    [Theory]
    [InlineData(10, false, 1)] // Crestron's Example 2
    [InlineData(3, true, 0)]
    [InlineData(9, true, 2)]
    public void CrestronGivesTiersForAnActiveCablesLength(double metres, bool usb3, int tiers)
    {
        var mark = CableMark.ActiveCable(metres, usb3 ? UsbBus.Usb3 : UsbBus.Usb2);
        // A-series Macs' hubs are unknown, so Crestron assumes one: a device behind 4 hubs is on tier 7, the limit.
        var report = DiagnosticEvaluator.Evaluate([Controller("C1", Hub("ROOT", Behind(4, Device("KEYBOARD"))))], Db.Platforms["macos-a-series"], [],
            externalDisplays: 0, marks: new Dictionary<string, CableMark> { ["HUB4|port1"] = mark }, guide: Db.Guides["crestron"]);

        var over = report.Findings.SingleOrDefault(finding => finding.SubjectId == "KEYBOARD" && finding.Kind == FactKind.PredictedRisk);
        Assert.Equal(tiers > 0, over != null);
        if (over != null)
        {
            Assert.StartsWith($"Crestron: tiers {7 + tiers} exceeds the maximum 7.", over.Message, StringComparison.Ordinal);
            Assert.Contains(over.CountParts, part => part.Element == PathElements.CableLength && part.Count == tiers);
        }
    }

    // Ochno does not count cable length: the same cable changes nothing, and only marked hubs count.
    [Fact]
    public void OchnoIgnoresACablesLength()
    {
        var mSeries = Db.Platforms["macos-apple-silicon"];
        DiagnosticReport With(CableMark mark) => DiagnosticEvaluator.Evaluate([Controller("C1", Hub("ROOT", Behind(4, Device("KEYBOARD"))))], mSeries, [],
            externalDisplays: 0, marks: new Dictionary<string, CableMark> { ["HUB4|port1"] = mark }, guide: Db.Guides["ochno"]);

        Assert.Equal(ConnectionStatus.Green, With(CableMark.ActiveCable(30, UsbBus.Usb2)).Connections["KEYBOARD"]);
        Assert.Equal(ConnectionStatus.Purple, With(CableMark.OfHubs(1)).Connections["KEYBOARD"]);
    }

    // usb4_router is not measured yet (#332): no guide counts it, so no result depends on it.
    [Fact]
    public void NoGuideCountsUsb4RoutersYet()
    {
        Assert.All(Db.Guides.Values, guide => Assert.All(guide.MeasureDefinitions.Values, measure => Assert.DoesNotContain(PathElements.Usb4Router, measure.Counts)));
    }

    // Every rule of a manufacturer guide quotes words that are in its notes or basis.
    [Fact]
    public void EveryManufacturerQuoteIsInTheNotesOrBasis()
    {
        foreach (var guide in Db.Guides.Values.Where(guide => guide.ProAv && guide.Find("own")?.Scalar is not true))
        {
            var text = string.Join("\n", (guide.Find("notes")?.Items ?? []).Select(note => note.Scalar as string).Append(guide.Find("basis.quote")?.Scalar as string));
            Assert.All(guide.Rules, rule => Assert.Contains(rule.Quote!, text, StringComparison.Ordinal));
        }
    }

    // #368: the connected computer is judged with what it measures (an M1 Max's tier limit 6: one hidden hub); a ticked
    // system only with database values. With "at least", Ochno has no value for A-series Macs' own hubs, so that system
    // counts them as unknown: six hubs are at least over the chain maximum (#574, was grey since #468). It never borrows
    // the Mac's measurement.
    [Fact]
    public void ThisComputerUsesItsMeasuredHubsAndATickedSystemOnlyTheDatabase()
    {
        var open = HardwareDatabase.LoadV4(
            Directory.EnumerateFiles(RealDatabaseV4Tests.Folder(), "*.yaml", SearchOption.AllDirectories)
                .ToDictionary(path => Path.GetRelativePath(RealDatabaseV4Tests.Folder(), path).Replace('\\', '/'),
                    path => File.ReadAllText(path).Replace("if unknown: measured", "if unknown: at least", StringComparison.Ordinal)));
        UsbNode[] tree = [Controller("C1", Hub("ROOT", Behind(6, Device("KEYBOARD"))).Connectable(true)) with { TierLimit = 6 }];
        var all = DiagnosticEvaluator.EvaluateAll(tree, [open.Platforms["macos-a-series"]], [], externalDisplays: 0, guide: open.Guides["ochno"],
            thisComputer: open.Platforms["macos-apple-silicon"]);
        CountPart ComputerHubOf(DiagnosticReport report) => report.Findings
            .First(finding => finding.SubjectId == "KEYBOARD" && finding.CountParts.Count > 0).CountParts
            .Single(part => part.Element == PathElements.ComputerHub);

        var measured = ComputerHubOf(all.ThisComputer!.Report);
        Assert.Equal(1, measured.Count);
        Assert.StartsWith("detected", measured.Origin, StringComparison.Ordinal);
        var ticked = all.Profiles.Single().Report;
        Assert.Equal(ConnectionStatus.Purple, ticked.Connections["KEYBOARD"]);
        Assert.False(ticked.NotDefined);
        Assert.Null(ComputerHubOf(ticked).Count);
    }

    // Owner decision 2026-12-07: a ticked system with this computer's operating system and chip is this computer, so it is
    // judged with what this computer measures; another system stays a simulation with database values only.
    [Fact]
    public void ATickedSystemLikeThisComputerUsesItsMeasurement()
    {
        UsbNode[] tree = [Controller("C1", Hub("ROOT", Behind(6, Device("KEYBOARD"))).Connectable(true)) with { TierLimit = 6 }];
        var all = DiagnosticEvaluator.EvaluateAll(tree, [Db.Platforms["macos-apple-silicon"], Db.Platforms["windows-intel"]], [], externalDisplays: 0,
            guide: Db.Guides["ochno"], thisComputer: Db.Platforms["macos-apple-silicon"]);
        string OriginOf(DiagnosticReport report) => report.Findings
            .First(finding => finding.SubjectId == "KEYBOARD" && finding.CountParts.Count > 0).CountParts
            .Single(part => part.Element == PathElements.ComputerHub).Origin;

        Assert.StartsWith("detected", OriginOf(all.Profiles[0].Report), StringComparison.Ordinal);
        Assert.DoesNotContain("detected", OriginOf(all.Profiles[1].Report), StringComparison.Ordinal);
    }

    // #369 review: a disconnected device makes the overall red, but the outcome group follows what is judged: a chain over
    // Ochno's maximum is still unstable.
    [Fact]
    public void AChainOverItsMaximumIsUnstableAlsoWithADisconnectedDevice()
    {
        UsbNode[] tree = [Controller("C1", Hub("ROOT", Behind(6, Device("KEYBOARD")), Device("MOUSE")))];
        var gone = new MissingDevice(Device("CAMERA"), "ROOT|port3", "Port 3", ["C1", "ROOT"]);
        var report = DiagnosticEvaluator.Evaluate(tree, Db.Platforms["windows-intel"], [gone], externalDisplays: 0, guide: Db.Guides["ochno"]);

        Assert.Equal(ConnectionStatus.Red, report.Overall);
        Assert.Equal(OutcomeKind.Unstable, OutcomeGroups.KindOf(SystemOutcome.From("Windows Intel", report)));
    }
}
