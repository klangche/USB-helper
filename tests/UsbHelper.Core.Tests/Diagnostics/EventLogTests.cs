using UsbHelper.Core.Database;
using UsbHelper.Core.Detection;
using UsbHelper.Core.Diagnostics;
using static UsbHelper.Core.Tests.Detection.TestTree;

namespace UsbHelper.Core.Tests.Diagnostics;

public class EventLogTests
{
    // A clock that stands still until moved, in UTC so the texts do not depend on the machine's time zone.
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 11, 2, 9, 30, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private readonly Clock clock = new();

    private EventLog NewLog() => new(clock);

    // Controller > root hub (port 1: hub with keyboard and an empty port, port 2: mouse).
    private static readonly IReadOnlyList<UsbNode> Desk = [Controller("C1", Hub("ROOT", Hub("HUB", Device("KEYBOARD"), null), Device("MOUSE")))];

    private static IEnumerable<string> Texts(EventLog log) => log.Entries.Select(entry => entry.Text);

    [Fact]
    public void EachEntryHasItsTimeAndText()
    {
        var log = NewLog();

        log.Add("Started");
        clock.Now = clock.Now.AddSeconds(5);
        log.Add("Reading USB devices");

        Assert.Equal(
            [new LogEntry(new DateTimeOffset(2026, 11, 2, 9, 30, 0, TimeSpan.Zero), "Started"),
             new LogEntry(new DateTimeOffset(2026, 11, 2, 9, 30, 5, TimeSpan.Zero), "Reading USB devices")],
            log.Entries);
    }

    [Fact]
    public void EveryNewEntryIsAnnounced()
    {
        var log = NewLog();
        var announced = new List<LogEntry>();
        log.Added += announced.Add;

        log.Add("Started");

        Assert.Equal(log.Entries, announced);
    }

    [Fact]
    public void DatabaseErrorsAreLoggedOneByOne()
    {
        var log = NewLog();

        log.DatabaseFailed([new DatabaseError("computers/a.yaml", 3, "bad value"), new DatabaseError("base.yaml", 0, "missing")]);

        Assert.Equal(
            ["Database not loaded: 2 errors", $"Database error: {new DatabaseError("computers/a.yaml", 3, "bad value")}",
             $"Database error: {new DatabaseError("base.yaml", 0, "missing")}"],
            Texts(log));
    }

    [Fact]
    public void ReadingTheTreeLogsTheControllersAndEveryOperatingSystemError()
    {
        var log = NewLog();

        log.TreeRead([Controller("C1", Hub("ROOT", Device("MOUSE", problem: "code 43"), null)),
            Controller("C2", Hub("ROOT2", Device("STICK")))]);

        Assert.Equal(["USB devices read: 2 controllers, 2 devices", "Error on MOUSE: code 43"], Texts(log));
    }

    [Fact]
    public void ReadingTheTreeLogsPerHubWhichPortsWindowsCallsUsbC()
    {
        var log = NewLog();
        var root = Hub("ROOT", Hub("DOCK", null, null), null, null);
        var dock = root.Children[0].Children[0];
        dock = dock with { Children = [dock.Children[0] with { UsbC = true }, dock.Children[1]] };
        root = root with { Children = [root.Children[0] with { UsbC = false, Children = [dock] }, root.Children[1] with { UsbC = true }, root.Children[2]] };

        log.TreeRead([Controller("C1", root), Controller("C2", Hub("ROOT2", null, null))]);

        // Ports Windows says nothing about are left out; a hub with none it says anything about has no line.
        Assert.Equal(
            ["USB devices read: 2 controllers, 0 devices", "Hubs of C1: 1; 1 on ports whose bus is not reported",
                "USB-C ports of ROOT: Port 1 no, Port 2 yes", "USB-C ports of DOCK: Port 1 yes"],
            Texts(log));
    }

    // #133: the monitors at start, then each one connected or removed.
    [Fact]
    public void DisplaysAreLoggedAtStartAndOnEveryChange()
    {
        var log = NewLog();
        DisplayMonitor panel = new("1", null, MonitorOutput.Internal);
        DisplayMonitor dell = new("2", "DELL U2723QE", MonitorOutput.Hdmi);
        DisplayMonitor lg = new("3", "LG HDR 4K", MonitorOutput.DisplayPort);

        log.Displays([panel, dell]);
        log.Displays([panel, dell]);
        log.Displays([panel, lg]);
        log.Displays(null);
        log.Displays(null);

        Assert.Equal(
            [
                "Displays read: 2",
                "Display: unnamed (built-in)",
                "Display: DELL U2723QE (HDMI)",
                "Display connected: LG HDR 4K (DisplayPort)",
                "Display disconnected: DELL U2723QE (HDMI)",
                "Displays could not be read",
            ],
            Texts(log));
    }

    // #143: a monitor shown under a USB node is logged when the link starts and when it ends.
    [Fact]
    public void DisplayLinksAreLoggedWhenTheyStartAndEnd()
    {
        var log = NewLog();
        var container = Guid.NewGuid();
        IReadOnlyList<UsbNode> tree = [Controller("C1", Hub("ROOT", Hub("MONITOR-HUB") with { ContainerId = container, Name = "Realtek hub" }))];
        DisplayMonitor samsung = new("M1", "LS27A600U", MonitorOutput.DisplayPort) { ContainerId = container };

        log.DisplayLinks(MonitorPlacement.Place(tree, [samsung]), tree);
        log.DisplayLinks(MonitorPlacement.Place(tree, [samsung]), tree);
        log.DisplayLinks(MonitorPlacement.Place([], [samsung]), []);

        Assert.Equal(
            [
                "Display under a USB device: LS27A600U (DisplayPort) under Realtek hub (same Windows container)",
                "Display no longer under a USB device: LS27A600U (DisplayPort)",
            ],
            Texts(log));
    }

    [Fact]
    public void AConnectIsOneEntry()
    {
        var log = NewLog();

        log.Changes(Desk, [new UsbChange(UsbChangeKind.Added, "HUB", Port("HUB", 2, Device("STICK")))]);

        var entry = Assert.Single(log.Entries);
        Assert.Equal("Connected: STICK on Port 2 of HUB", entry.Text);
        Assert.Equal(clock.Now, entry.Time);
    }

    // #274: the kind of a device as the operating system reports it, after its connect.
    [Fact]
    public void AConnectedDeviceHasItsKindLogged()
    {
        var log = NewLog();
        var webcam = Device("WEBCAM") with { DeviceKind = UsbDeviceKind.CameraAndAudio };

        log.Changes(Desk, [new UsbChange(UsbChangeKind.Added, "HUB", Port("HUB", 2, webcam))]);

        Assert.Equal(["Connected: WEBCAM on Port 2 of HUB", "Device kind of WEBCAM: camera and audio"], Texts(log));
    }

    [Fact]
    public void AConnectedHubWithDevicesLogsTheKindOfEachDeviceButNotOfTheHub()
    {
        var log = NewLog();
        var hub = Hub("HUB2", Device("HEADSET") with { DeviceKind = UsbDeviceKind.Audio },
            Device("STICK") with { DeviceKind = UsbDeviceKind.Unknown });

        log.Changes(Desk, [new UsbChange(UsbChangeKind.Added, "HUB", Port("HUB", 2, hub))]);

        Assert.Equal(
        [
            "Connected: HUB2 on Port 2 of HUB", "Connected: HEADSET on Port 1 of HUB2", "Connected: STICK on Port 2 of HUB2",
            "Device kind of HEADSET: audio", "Device kind of STICK: unknown",
        ], Texts(log));
    }

    [Fact]
    public void ReadingTheTreeLogsTheKindOfEveryDevice()
    {
        var log = NewLog();

        log.TreeRead([Controller("C1", Hub("ROOT", Device("CAMERA") with { DeviceKind = UsbDeviceKind.Camera },
            Device("KEYBOARD") with { DeviceKind = UsbDeviceKind.Neither }))]);

        Assert.Equal(
            ["USB devices read: 1 controllers, 2 devices", "Device kind of CAMERA: camera", "Device kind of KEYBOARD: neither camera nor audio"],
            Texts(log));
    }

    [Fact]
    public void ADisconnectNamesEverythingThatWasBehindThePort()
    {
        var log = NewLog();

        log.Changes(Desk, [new UsbChange(UsbChangeKind.Removed, "ROOT", Port("ROOT", 1, null))]);

        Assert.Equal(["Disconnected: HUB from Port 1 of ROOT", "Disconnected: KEYBOARD from Port 1 of HUB"], Texts(log));
    }

    [Fact]
    public void AReconnectIsOneEntry()
    {
        var log = NewLog();

        log.Changes(Desk, [new UsbChange(UsbChangeKind.Reconnected, "ROOT", Port("ROOT", 2, Device("MOUSE")))]);

        Assert.Equal(["Reconnected: MOUSE on Port 2 of ROOT"], Texts(log));
    }

    [Fact]
    public void ANewOperatingSystemErrorIsOneEntryAndAnOldOneIsNotRepeated()
    {
        var log = NewLog();
        var broken = Port("ROOT", 2, Device("MOUSE", problem: "code 43"));

        log.Changes(Desk, [new UsbChange(UsbChangeKind.Changed, "ROOT", broken)]);
        var after = UsbTree.Apply(Desk, [new UsbChange(UsbChangeKind.Changed, "ROOT", broken)]);
        log.Changes(after, [new UsbChange(UsbChangeKind.Changed, "ROOT", broken)]);

        Assert.Equal(["Error on MOUSE: code 43"], Texts(log));
    }

    [Fact]
    public void AnErrorOnAPortNamesItsHub()
    {
        var log = NewLog();

        log.Changes(Desk, [new UsbChange(UsbChangeKind.Changed, "ROOT", Port("ROOT", 2, null) with { Problem = "port failed" })]);

        Assert.Equal(["Disconnected: MOUSE from Port 2 of ROOT", "Error on Port 2 of ROOT: port failed"], Texts(log));
    }

    [Fact]
    public void ControllersThatComeAndGoAreLogged()
    {
        var log = NewLog();
        var second = Controller("C2", Hub("ROOT2", Device("STICK")));

        log.Changes(Desk, [new UsbChange(UsbChangeKind.Added, null, second)]);
        log.Changes([.. Desk, second], [new UsbChange(UsbChangeKind.Removed, null, second)]);

        Assert.Equal(["Connected: controller C2", "Connected: STICK on Port 1 of ROOT2",
            "Disconnected: controller C2", "Disconnected: STICK from Port 1 of ROOT2"], Texts(log));
    }

    [Theory]
    [InlineData(true, "Profile checked: windows-amd")]
    [InlineData(false, "Profile unchecked: windows-amd")]
    public void AProfileCheckChangeIsOneEntry(bool isChecked, string text)
    {
        var log = NewLog();

        log.ProfileChecked("windows-amd", isChecked);

        Assert.Equal([text], Texts(log));
    }

    // #307: each choice as the menu names it.
    [Theory]
    [InlineData(0, "Cable mark: +1 hub on the line to HUB")]
    [InlineData(1, "Cable mark: +2 hubs (active extension) on the line to HUB")]
    [InlineData(2, "Cable mark: +3 hubs on the line to HUB")]
    [InlineData(3, "Cable mark: +1 tier on the line to HUB")]
    [InlineData(-1, "Cable mark removed from the line to HUB")]
    public void ACableMarkIsOneEntry(int choice, string text)
    {
        var log = NewLog();

        log.CableMark("HUB", choice < 0 ? null : Core.Topology.CableMark.Choices[choice]);

        Assert.Equal([text], Texts(log));
    }

    private static readonly Finding UnknownLimit = new(FactKind.Unknown, DiagnosticEvaluator.ComputerId, "Latitude 7450", "limits.max_hubs is unknown.");
    private static readonly Finding Risk = new(FactKind.PredictedRisk, "KEYBOARD", "KEYBOARD", "Tier 3 is above the maximum of 2.");

    [Fact]
    public void EveryFindingIsLoggedUnknownLimitsIncluded()
    {
        var log = NewLog();

        log.Findings([("windows-amd", UnknownLimit), ("windows-amd", Risk), (null, UnknownLimit)]);

        Assert.Equal(
            ["Finding (windows-amd, unknown): Latitude 7450: limits.max_hubs is unknown.",
             "Finding (windows-amd, risk): KEYBOARD: Tier 3 is above the maximum of 2.",
             "Finding (no profile, unknown): Latitude 7450: limits.max_hubs is unknown."],
            Texts(log));
    }

    [Fact]
    public void AFindingIsLoggedWhenItAppearsNotOnEveryRefresh()
    {
        var log = NewLog();

        log.Findings([("p", Risk)]);
        log.Findings([("p", Risk), ("p", UnknownLimit)]);
        log.Findings([("p", UnknownLimit)]);
        log.Findings([("p", Risk), ("p", UnknownLimit)]); // The risk came back.

        Assert.Equal(
            ["Finding (p, risk): KEYBOARD: Tier 3 is above the maximum of 2.",
             "Finding (p, unknown): Latitude 7450: limits.max_hubs is unknown.",
             "Finding (p, risk): KEYBOARD: Tier 3 is above the maximum of 2."],
            Texts(log));
    }

    [Fact]
    public void ExportHasOneLinePerEntryWithDateAndTime()
    {
        var log = NewLog();
        log.Add("Started");
        clock.Now = clock.Now.AddMinutes(1);
        log.Findings([("p", UnknownLimit)]);

        Assert.Equal(
            "2026-11-02 09:30:00  Started" + Environment.NewLine
            + "2026-11-02 09:31:00  Finding (p, unknown): Latitude 7450: limits.max_hubs is unknown." + Environment.NewLine,
            log.Export());
    }

    // #230: the company and the licensed email are logged at start and on every change, and head the export.
    [Fact]
    public void CompanyAndLicensedEmailAreLoggedWhenTheyChange()
    {
        var log = NewLog();

        log.CompanyAndLicence(null, null); // Nothing set at start: nothing to log.
        log.CompanyAndLicence("Acme AB", "test@example.com");
        log.CompanyAndLicence("Acme AB", "test@example.com"); // Unchanged.
        log.CompanyAndLicence("Acme Ltd", "test@example.com");
        log.CompanyAndLicence(null, null);

        Assert.Equal(["Company: Acme AB", "Licensed to: test@example.com", "Company: Acme Ltd", "Company: none", "Licensed to: none"], Texts(log));
    }

    [Fact]
    public void ExportStartsWithTheCompanyAndLicensedEmailWhenSet()
    {
        var log = NewLog();
        log.CompanyAndLicence("Acme AB", "test@example.com");
        log.Clear(); // The header follows what is set now, not what is left in the log.
        log.Add("Started");

        Assert.Equal(
            "Company: Acme AB" + Environment.NewLine
            + "Licensed to: test@example.com" + Environment.NewLine
            + Environment.NewLine
            + "2026-11-02 09:30:00  Started" + Environment.NewLine,
            log.Export());

        log.CompanyAndLicence(null, "test@example.com");
        Assert.StartsWith("Licensed to: test@example.com" + Environment.NewLine + Environment.NewLine + "2026", log.Export());
    }

    // #206: "Refresh and clear log" starts a fresh log; what was logged before is logged again when it shows.
    [Fact]
    public void ClearEmptiesTheLogAnnouncesItAndLogsFindingsAgain()
    {
        var log = NewLog();
        var cleared = 0;
        log.Cleared += () => cleared++;
        var finding = ((string?)null, new Finding(FactKind.Unknown, "HUB", "HUB", "Something is unknown."));
        log.Add("Started");
        log.Findings([finding]);

        log.Clear();

        Assert.Empty(log.Entries);
        Assert.Equal(1, cleared);
        log.Findings([finding]);
        Assert.Single(log.Entries);
    }

    // #298: the hubs per bus of each controller, so a log shows how the operating system splits a USB 3 hub.
    [Fact]
    public void ReadingTheTreeLogsTheHubsPerBusOfEachController()
    {
        var log = NewLog();

        log.TreeRead([Controller("C1", RootWithBuses("ROOT", Hub("HUB-USB2", Device("KEYBOARD")), Hub("HUB-USB3", Device("DISK"))))]);

        Assert.Equal(["USB devices read: 1 controllers, 2 devices", "Hubs of C1: 2 (1+1) (USB 2+USB 3)"], Texts(log));
    }

    // #358: a difference is logged once per session, also when it goes away and comes back; the export keeps the current ones.
    [Fact]
    public void EachPortDifferenceIsLoggedOnce()
    {
        var log = NewLog();
        const string usb2 = "On Port 2 the Camera runs on USB 2 (USB 3 on Port 1).";

        log.PortsTested("Tested on 2 of 3 ports.", [usb2]);
        log.PortsTested("Tested on 2 of 3 ports.", []);
        log.PortsTested("Tested on 2 of 3 ports.", [usb2]);

        Assert.Equal([usb2], Texts(log));
        Assert.EndsWith(usb2 + Environment.NewLine, log.Export());
    }

    // #600: system log events are logged with the system's time, the node's name, and never guessed onto a device.
    [Fact]
    public void SystemEventsAreLoggedByTimeWithTheMatchedDeviceOrWithout()
    {
        var log = NewLog();
        var later = new DateTimeOffset(2026, 11, 2, 9, 0, 5, TimeSpan.Zero);
        var earlier = later.AddSeconds(-5);

        log.SystemEvents(Desk,
        [
            new SystemLogEvent(later, SystemLogEventKind.DeviceReset, "MOUSE"),
            new SystemLogEvent(earlier, SystemLogEventKind.SurpriseRemoval, null),
            new SystemLogEvent(later, SystemLogEventKind.RetriedIo, "GONE"),
        ]);

        Assert.Equal(
        [
            "System log: a device removed without eject (not matched to a device in the tree)",
            "System log: MOUSE was reset by the system",
            "System log: a device had an input/output operation retried (not matched to a device in the tree)",
        ],
        Texts(log));
        Assert.Equal(earlier, log.Entries[0].Time);
    }
}
