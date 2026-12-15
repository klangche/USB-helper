using UsbHelper.Core.Database;
using UsbHelper.Core.Detection;
using UsbHelper.Core.Diagnostics;
using UsbHelper.Core.Tests.Database;
using static UsbHelper.Core.Tests.Detection.TestTree;

namespace UsbHelper.Core.Tests.Diagnostics;

public class DisplayEvaluatorTests
{
    private static readonly IReadOnlyList<UsbNode> Desk = [Controller("C1", Hub("ROOT", Device("MOUSE")))];

    private static ResolvedProfile Profile(string maxExternal = "2", string status = "verified", string extra = "", string displays = "")
    {
        using var db = new TestDatabase();
        db.UsbHelper["tiers.max"] = "7";
        db.Write("computers/c.yaml", $"""
            platform: test
            chip_family: platform
            manufacturer: Test
            model: Test laptop
            displays:
              max_external: {maxExternal}
            {displays}
            verification:
              status: {status}
            {extra}
            """);
        var loaded = db.Load();
        var profile = loaded.Computers.Values.Single();
        Guides.Add(profile, loaded.DefaultGuide);
        return profile;
    }

    // The guide each profile was loaded with: USB-Helper's, with a tier limit so the lines are judged.
    private static readonly Dictionary<ResolvedProfile, Guide> Guides = [];

    private static DiagnosticReport Evaluate(IReadOnlyList<UsbNode> tree, ResolvedProfile? profile, int? displays) =>
        DiagnosticEvaluator.Evaluate(tree, profile, [], displays, guide: profile == null ? null : Guides.GetValueOrDefault(profile));

    private static readonly DisplayMonitor Left = new("L", "LS27A600U", MonitorOutput.DisplayPort);
    private static readonly DisplayMonitor Right = new("R", "LS27A600U", MonitorOutput.UsbTunnel);
    private const string NoMst = "⚠ No MST on Test laptop: this display is duplicated. Use a second USB-C port or DisplayLink to extend it.";

    private static DiagnosticReport Evaluate(ResolvedProfile profile, params DisplayMonitor[] monitors) =>
        DiagnosticEvaluator.Evaluate(Desk, profile, [], DisplayMonitor.ExternalCount(monitors), monitors: monitors, guide: Guides.GetValueOrDefault(profile));

    // Owner decision 2026-11-17 (#285): MST comes from the guide (1 or 0) unless the computer file states it.
    [Theory]
    [InlineData("0", true)]
    [InlineData("1", false)]
    public void MstComesFromTheGuide(string mst, bool noMst)
    {
        using var db = new TestDatabase();
        db.UsbHelper["platforms.test.chips.platform.limits.mst"] = mst;
        db.WriteComputer("computers/c.yaml", "Test laptop");
        var loaded = db.Load();

        var report = DiagnosticEvaluator.Evaluate(Desk, loaded.Computers.Values.Single(), [], 2, monitors: [Left, Right], guide: loaded.DefaultGuide);

        Assert.Equal(ConnectionStatus.Green, report.Connections.GetValueOrDefault("L", ConnectionStatus.Green));
        Assert.Equal(ConnectionStatus.Green, report.Connections.GetValueOrDefault("R", ConnectionStatus.Green)); // #296: never unstable.
        Assert.Equal(noMst, report.NoMst);
    }

    // Owner decision in #144: without MST, the first DisplayPort display is judged as usual, every further one is orange.
    [Fact]
    public void WithoutMstASecondDisplayPortDisplayIsAWarningNotAStatus()
    {
        var report = Evaluate(Profile(maxExternal: "3", displays: "  mst: false"), Left, Right);

        Assert.Equal(ConnectionStatus.Green, report.Connections["L"]);
        Assert.Equal(ConnectionStatus.Green, report.Connections["R"]);
        Assert.Equal(ConnectionStatus.Green, report.Overall);
        Assert.True(report.NoMst);
        var finding = Assert.Single(report.Findings, finding => finding.Message == NoMst);
        Assert.Equal(FactKind.PredictedRisk, finding.Kind);
        Assert.Equal("R", finding.SubjectId);
    }

    // Owner 2026-12-11: MST drives 2 displays on one chain; a third on the same chain needs DisplayLink. Which port a
    // display uses is not detected, so every DisplayPort display past the second gets the warning; it stays green.
    [Fact]
    public void WithMstAThirdDisplayPortDisplayIsToldItNeedsDisplayLink()
    {
        DisplayMonitor third = new("T", "LS27A600N", MonitorOutput.DisplayPort);

        var report = Evaluate(Profile(maxExternal: "4", displays: "  mst: true"), Left, Right, third);

        Assert.Equal(ConnectionStatus.Green, report.Overall);
        Assert.False(report.NoMst);
        var finding = Assert.Single(report.Findings, finding => finding.Message == DisplayEvaluator.MstChainMessage);
        Assert.Equal((FactKind.PredictedRisk, "T"), (finding.Kind, finding.SubjectId));
        Assert.DoesNotContain(Evaluate(Profile(maxExternal: "4", displays: "  mst: true"), Left, Right).Findings,
            finding => finding.Message == DisplayEvaluator.MstChainMessage);
    }

    [Fact]
    public void UnknownMstGivesNoMstFindingOnlyAnUnknown()
    {
        var report = Evaluate(Profile(maxExternal: "3", displays: "  mst: null"), Left, Right);

        Assert.DoesNotContain(report.Findings, finding => finding.Message == NoMst);
        Assert.False(report.Connections.ContainsKey("R"));
        Assert.Equal(ConnectionStatus.Green, report.Overall);
        Assert.Contains(report.Findings, finding => finding.Kind == FactKind.Unknown && finding.Message.Contains("displays.mst", StringComparison.Ordinal));
    }

    [Fact]
    public void ADisplayLinkOrHdmiDisplayNeverGetsTheMstMessage()
    {
        DisplayMonitor displayLink = new("D", "HP E24", MonitorOutput.Indirect);
        DisplayMonitor hdmi = new("H", "DELL", MonitorOutput.Hdmi);

        var report = Evaluate(Profile(maxExternal: "3", displays: "  mst: false"), Left, displayLink, hdmi);

        Assert.DoesNotContain(report.Findings, finding => finding.Message == NoMst);
        Assert.Equal(ConnectionStatus.Green, report.Overall);
    }

    [Fact]
    public void AboveMaxExternalStaysUnstable()
    {
        var report = Evaluate(Profile(maxExternal: "1", displays: "  mst: false"), Left, Right);

        Assert.Equal(ConnectionStatus.Purple, report.Overall);
        Assert.Equal(ConnectionStatus.Green, report.Connections["R"]);
        Assert.Contains(report.Findings, finding => finding.Message == NoMst);
    }

    [Fact]
    public void UnknownDisplayCountIsNamedButNotJudged()
    {
        var report = Evaluate(Desk, Profile(), null);

        Assert.Equal(LimitState.Unknown, report.Displays.State);
        Assert.Equal(ConnectionStatus.Green, report.Overall); // Owner decision in #39: unknowns are findings, not grey.
        Assert.Contains(report.Findings, finding => finding.Kind == FactKind.Unknown && finding.Message == "The number of external displays is not known.");
    }

    [Fact]
    public void NoExternalDisplayNeedsNoDisplayLimit()
    {
        var report = Evaluate(Desk, Profile(maxExternal: "null"), 0);

        Assert.Equal(LimitState.Within, report.Displays.State);
        Assert.Equal(ConnectionStatus.Green, report.Overall);
    }

    [Fact]
    public void DisplaysWithinVerifiedLimitAreGreen()
    {
        var report = Evaluate(Desk, Profile(), 2);

        Assert.Equal(new DisplayCheck(2, 2, true, "computers/c.yaml", LimitState.Within, []), report.Displays with { DisplayLinkAdapters = [] });
        Assert.Equal(ConnectionStatus.Green, report.Overall);
        Assert.Contains(report.Findings, finding => finding.Kind == FactKind.DetectedFact && finding.Message.StartsWith("2 external displays are active"));
        Assert.Contains(report.Findings, finding => finding.Kind == FactKind.VerifiedDatabaseFact && finding.Message == "displays.max_external = 2 (computers/c.yaml).");
    }

    [Fact]
    public void TooManyDisplaysIsUnstableWithARisk()
    {
        var report = Evaluate(Desk, Profile(maxExternal: "1"), 2);

        Assert.Equal(LimitState.Exceeded, report.Displays.State);
        Assert.Equal(ConnectionStatus.Purple, report.Overall);
        Assert.Contains(report.Findings, finding => finding.Kind == FactKind.PredictedRisk && finding.Message == "2 external displays are active; displays.max_external is 1.");
    }

    [Fact]
    public void UnknownDisplayLimitIsNamedButNotJudged()
    {
        var report = Evaluate(Desk, Profile(maxExternal: "null"), 1);

        Assert.Equal(LimitState.Unknown, report.Displays.State);
        Assert.Equal(ConnectionStatus.Green, report.Overall);
        Assert.Contains(report.Findings, finding => finding.Kind == FactKind.Unknown && finding.Message.StartsWith("displays.max_external is unknown"));
    }

    [Fact]
    public void UnknownDisplayLimitOfASimulatedSystemIsNotAFinding()
    {
        var profile = Profile(maxExternal: "null");
        var report = DiagnosticEvaluator.Evaluate(Desk, profile, [], 1, guide: Guides[profile], measured: false);

        Assert.DoesNotContain(report.Findings, finding => finding.Message.StartsWith("displays.max_external is unknown"));
        Assert.Equal(ConnectionStatus.Green, report.Overall);
    }

    [Fact]
    public void TooManyDisplaysOnAnUnverifiedLimitHasABriefWithoutUnverified()
    {
        var report = Evaluate(Desk, Profile(status: "unverified"), 3);

        var finding = Assert.Single(report.Findings, finding => finding.Kind == FactKind.PredictedRisk);
        Assert.Equal("3 external displays are active; displays.max_external is 2 (unverified limit).", finding.Message);
        Assert.Equal("3 external displays are active; displays.max_external is 2.", finding.Brief);
    }

    [Fact]
    public void UnverifiedDisplayLimitIsJudged()
    {
        var report = Evaluate(Desk, Profile(status: "unverified"), 1);

        Assert.Equal(LimitState.Within, report.Displays.State);
        Assert.False(report.Displays.Verified);
        Assert.Equal(ConnectionStatus.Green, report.Overall);
    }

    [Fact]
    public void PortCapabilitiesAreListedOnlyAsTheProfileStatesThem()
    {
        const string ports = """
            ports:
              left_front:
                location: left side, front
                usb: usb-c
                thunderbolt: 4
                displayport_alt_mode: true
                displayport_mst: null
              right:
                usb: usb-c
                displayport_alt_mode: false
                limitations:
                  - "Charging only below 15 W."
            """;

        var report = Evaluate(Desk, Profile(extra: ports), 0);

        Assert.Contains(new Finding(FactKind.VerifiedDatabaseFact, DiagnosticEvaluator.ComputerId, "Port left_front (left side, front)",
            "USB: usb-c; Thunderbolt 4; DisplayPort Alt Mode: yes."), report.Findings);
        Assert.Contains(new Finding(FactKind.Unknown, DiagnosticEvaluator.ComputerId, "Port left_front (left side, front)",
            "Unknown: DisplayPort MST."), report.Findings);
        Assert.Contains(new Finding(FactKind.VerifiedDatabaseFact, DiagnosticEvaluator.ComputerId, "Port right",
            "USB: usb-c; DisplayPort Alt Mode: no."), report.Findings);
        Assert.Contains(new Finding(FactKind.VerifiedDatabaseFact, DiagnosticEvaluator.ComputerId, "Port right", "Charging only below 15 W."), report.Findings);
    }

    [Fact]
    public void PortCapabilitiesFromUnverifiedProfileAreUnknown()
    {
        var report = Evaluate(Desk, Profile(status: "unverified", extra: "ports:\n  left:\n    displayport_alt_mode: true"), 0);

        Assert.Contains(new Finding(FactKind.Unknown, DiagnosticEvaluator.ComputerId, "Port left", "DisplayPort Alt Mode: yes."), report.Findings);
    }

    [Fact]
    public void DisplayRestrictionsAreListed()
    {
        var report = Evaluate(Desk, Profile(displays: "  restrictions:\n    - \"HDMI and the left port share one display output.\""), 0);

        Assert.Contains(report.Findings, finding => finding.Kind == FactKind.VerifiedDatabaseFact && finding.Message == "HDMI and the left port share one display output.");
    }

    [Fact]
    public void DisplayLinkAdapterIsDetectedInTheTree()
    {
        var adapter = Device("DOCK-DL") with { VendorId = 0x17E9, ProductId = 0x6006 };
        IReadOnlyList<UsbNode> tree = [Controller("C1", Hub("ROOT", Hub("DOCK", adapter)))];

        var report = Evaluate(tree, Profile(extra: "ports:\n  left:\n    displaylink: true"), 0);

        Assert.Equal(["DOCK-DL"], report.Displays.DisplayLinkAdapters);
        Assert.Contains(report.Findings, finding => finding.Kind == FactKind.DetectedFact && finding.SubjectId == "DOCK-DL");
        Assert.Equal(ConnectionStatus.Green, report.Overall);
    }

    [Fact]
    public void DisplayLinkOnComputerWithoutSupportIsARisk()
    {
        var adapter = Device("DL") with { VendorId = 0x17E9, ProductId = 0x6006 };

        var report = Evaluate([Controller("C1", Hub("ROOT", adapter))], Profile(extra: "ports:\n  left:\n    displaylink: false"), 0);

        Assert.Equal(ConnectionStatus.Orange, report.Overall); // A documented limitation: potentially unstable.
        Assert.Contains(report.Findings, finding => finding.Kind == FactKind.PredictedRisk && finding.Message.StartsWith("A DisplayLink adapter is connected, but"));
    }

    [Fact]
    public void DisplayLinkWithUnknownSupportIsNamedButNotJudged()
    {
        var adapter = Device("DL") with { VendorId = 0x17E9, ProductId = 0x6006 };

        var report = Evaluate([Controller("C1", Hub("ROOT", adapter))], Profile(), 0);

        Assert.Equal(ConnectionStatus.Green, report.Overall);
        Assert.Contains(report.Findings, finding => finding.Kind == FactKind.Unknown && finding.Message.Contains("DisplayLink is unknown"));
    }
}
