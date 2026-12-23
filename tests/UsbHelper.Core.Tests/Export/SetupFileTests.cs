using UsbHelper.Core.Detection;
using UsbHelper.Core.Diagnostics;
using UsbHelper.Core.Export;
using UsbHelper.Core.Topology;
using static UsbHelper.Core.Tests.Detection.TestTree;

namespace UsbHelper.Core.Tests.Export;

// #135: setup.json, everything detected, readable and loadable again as test input.
public class SetupFileTests
{
    // Windows device paths carry serial numbers; the export must not.
    private const string Serial = "4C530001234567";

    private static IReadOnlyList<UsbNode> Desk()
    {
        var stick = Device($@"USB\VID_0781&PID_5567\{Serial}") with { Name = "Cruzer", VendorId = 0x0781, ProductId = 0x5567, LinkSpeed = UsbLinkSpeed.SuperPlus };
        var root = Hub("ROOT", Hub("HUB", stick, null), null) with { Name = "Root hub" };
        root = root with { Children = [root.Children[0] with { UsbC = true, UserConnectable = true }, root.Children[1]] };
        return [Controller("PCI\\VEN_8086", root) with { Name = "Intel USB 3.2" }];
    }

    // The full report JSON wraps the setup; fields a newer app adds are ignored, so the format stays readable both ways.
    [Fact]
    public void AReportJsonLoadsItsSetupAndIgnoresUnknownFields()
    {
        var inner = """{"format_version":1,"future_field":{"a":1},"app_version":"9.9","date":"2026-12-22","computer":{"manufacturer":"X","model":"Y"},"checked_profiles":[],"controllers":[],"results":[]}""";
        var report = "{\"format\":2,\"something_new\":true,\"setup\":" + inner + "}";

        Assert.Equal("9.9", SetupFile.FromJson(report).AppVersion);
        Assert.Equal("9.9", SetupFile.FromJson(inner).AppVersion);
    }

    [Fact]
    public void IdsArePositionsInTheTreeWithoutSerialNumbers()
    {
        var (tree, marks) = SetupFile.Anonymize(Desk(), new Dictionary<string, CableMark> { ["ROOT|port1"] = CableMark.OfHubs(2) });

        var all = Flatten(tree).ToList();
        Assert.Equal(["1", "1/1", "1/1/1", "1/1/1/1", "1/1/1/1/1", "1/1/1/1/1/1", "1/1/1/1/2", "1/1/2"], all.Select(node => node.Id));
        Assert.DoesNotContain(all, node => node.Id.Contains(Serial, StringComparison.Ordinal));
        Assert.Equal("Cruzer", all[5].Name); // Everything else is kept.
        Assert.Equal((ushort)0x0781, all[5].VendorId);
        Assert.True(all[2].UsbC);
        Assert.Equal(new Dictionary<string, CableMark> { ["1/1/1"] = CableMark.OfHubs(2) }, marks);
    }

    [Fact]
    public void AnUnidentifiedDeviceKeepsItsPlaceholderId()
    {
        // An id that starts with its port's id and "|" stands for a hub or device Windows could not identify.
        IReadOnlyList<UsbNode> tree = [Controller("C1", Hub("ROOT", Device("ROOT|port1|device") with { Problem = "code 43" }))];

        var (anonymous, _) = SetupFile.Anonymize(tree, new Dictionary<string, CableMark>());

        Assert.Equal("1/1/1|device", Flatten(anonymous).Last().Id);
    }

    // #193: a companion port id is a Windows hub id, which can hold a serial number; it gets the companion's position.
    [Fact]
    public void CompanionPortIdsGetTheCompanionsPositionAndTheBusIsKept()
    {
        var root = Hub("ROOT", null, null);
        root = root with
        {
            Children =
            [
                root.Children[0] with { Bus = UsbBus.Usb2, CompanionPortId = "ROOT|port2" },
                root.Children[1] with { Bus = UsbBus.Usb3, CompanionPortId = $@"USB\VID_1234\{Serial}|port4" },
            ],
        };

        var (anonymous, _) = SetupFile.Anonymize([Controller("C1", root)], new Dictionary<string, CableMark>());

        var ports = Flatten(anonymous).Where(node => node.Kind == UsbNodeKind.Port).ToList();
        Assert.Equal("1/1/2", ports[0].CompanionPortId);
        Assert.Equal(UsbBus.Usb2, ports[0].Bus);
        Assert.Null(ports[1].CompanionPortId); // Not in the tree: dropped, never exported as it was.
        Assert.Equal(UsbBus.Usb3, ports[1].Bus);
    }

    // Container ids (#143) identify physical devices; the export keeps only which ones are equal.
    [Fact]
    public void ContainerIdsAreReplacedButStillLink()
    {
        var samsung = Guid.NewGuid();
        IReadOnlyList<UsbNode> tree = [Controller("C1", Hub("ROOT",
            Hub("MONITOR-HUB", Device("CAM") with { ContainerId = samsung }) with { ContainerId = samsung },
            Device("WEBCAM") with { ContainerId = MonitorPlacement.ThisComputer }))];
        IReadOnlyList<DisplayMonitor> monitors =
            [new("M1", "LS27A600U", MonitorOutput.DisplayPort) { ContainerId = samsung }, new("M2", "Panel", MonitorOutput.Internal)];

        var (anonymousTree, anonymousMonitors) = SetupFile.AnonymizeContainers(tree, monitors);

        var nodes = Flatten(anonymousTree).ToList();
        var replaced = nodes.Single(node => node.Id == "MONITOR-HUB").ContainerId;
        Assert.NotEqual(samsung, replaced);
        Assert.NotNull(replaced);
        Assert.Equal(replaced, nodes.Single(node => node.Id == "CAM").ContainerId);
        Assert.Equal(MonitorPlacement.ThisComputer, nodes.Single(node => node.Id == "WEBCAM").ContainerId); // Well known, kept.
        Assert.Equal(replaced, anonymousMonitors![0].ContainerId);
        Assert.Null(anonymousMonitors[1].ContainerId);
        Assert.Equal(["MONITOR-HUB"], MonitorPlacement.Place(anonymousTree, anonymousMonitors).Linked.Keys);
    }

    [Fact]
    public void TheJsonRoundTrips()
    {
        var (tree, marks) = SetupFile.Anonymize(Desk(), new Dictionary<string, CableMark> { ["ROOT|port1"] = CableMark.OfHubs(2) });
        var setup = new SetupFile(
            AppVersion: "0.6.0-beta.3",
            Date: new DateOnly(2026, 11, 3),
            Computer: new ComputerIdentity("Dell Inc.", "Latitude 7450", "Intel Core Ultra 7", "windows-intel", "DESK-1"),
            CheckedProfiles: ["windows-intel"],
            Controllers: tree,
            Marks: marks,
            Displays: [new DisplayMonitor("1", "DELL U2723QE", MonitorOutput.Hdmi)],
            Results: [new SetupResult("windows-intel", "Windows (Intel)", ConnectionStatus.Purple,
                [new SetupFinding(FactKind.Unknown, "This computer", "limits.max_hubs is unknown.")])]);

        var json = setup.ToJson();
        var read = SetupFile.FromJson(json);

        Assert.Contains("\"format_version\": 1", json);
        Assert.Contains("\"output\": \"hdmi\"", json); // Readable words, not numbers.
        Assert.Contains("\"kind\": \"device\"", json);
        Assert.Contains("\"vendor_id\": \"0781\"", json);
        Assert.Contains("\"link_speed\": \"super_plus\"", json); // #524
        Assert.DoesNotContain("is_display_link", json); // Worked out from the vendor id, not stored.
        Assert.Equal(json, read.ToJson());
        Assert.Equal(setup.Computer, read.Computer);
        Assert.Equal(Flatten(setup.Controllers).Select(node => node with { Children = [] }), Flatten(read.Controllers).Select(node => node with { Children = [] }));
        Assert.Equal(setup.Marks, read.Marks);
    }

    // #577: the USB4 rate is written as its values, not its label, and left out when unknown.
    [Fact]
    public void TheUsb4RateIsWrittenAsItsValues()
    {
        var known = new UsbNode("c1", UsbNodeKind.Controller, "Controller", []) { Usb4Rate = Usb4LinkRate.Create(40, 2, true) };
        var setup = Minimal() with { Controllers = [known, known with { Id = "c2", Usb4Rate = null }] };

        var json = setup.ToJson();

        Assert.Contains("\"usb4_rate\": {\n        \"lane_gbps\": 40,\n        \"lanes\": 2,\n        \"asymmetric\": true\n      }", json.ReplaceLineEndings("\n"));
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(json, "usb4_rate"));
        Assert.DoesNotContain("label", json);
        Assert.Equal(setup.Controllers.Select(node => node.Usb4Rate), SetupFile.FromJson(json).Controllers.Select(node => node.Usb4Rate));
    }

    // #307: a mark is written as its hubs and tiers; an older file's plain number N is read as +N hubs.
    [Fact]
    public void MarksAreHubsAndTiersAndAnOldNumberIsReadAsHubs()
    {
        var setup = Minimal() with { Marks = new Dictionary<string, CableMark> { ["1/1/1"] = CableMark.OfTiers(2), ["1/1/2"] = CableMark.OfHubs(1) } };
        var json = setup.ToJson();

        Assert.Contains("\"1/1/1\": {\n      \"hubs\": 0,\n      \"tiers\": 2\n    }", json.ReplaceLineEndings("\n"));
        Assert.Equal(setup.Marks, SetupFile.FromJson(json).Marks);

        var old = json.ReplaceLineEndings("\n").Replace("{\n      \"hubs\": 0,\n      \"tiers\": 2\n    }", "2", StringComparison.Ordinal);
        Assert.Equal(CableMark.OfHubs(2), SetupFile.FromJson(old).Marks["1/1/1"]);
        Assert.Equal(new CableMark(2, 2), SetupFile.FromJson(old).Marks["1/1/1"]);
    }

    // #331: an active cable keeps its length and bus; a file without them reads as before.
    [Fact]
    public void AnActiveCableKeepsItsLengthAndBus()
    {
        var setup = Minimal() with { Marks = new Dictionary<string, CableMark> { ["1/1/1"] = CableMark.ActiveCable(10, UsbBus.Usb3) } };
        var json = setup.ToJson();

        Assert.Contains("\"metres\": 10,\n      \"bus\": \"usb3\"", json.ReplaceLineEndings("\n"));
        var read = SetupFile.FromJson(json).Marks["1/1/1"];
        Assert.Equal(10, read.Metres);
        Assert.Equal(UsbBus.Usb3, read.Bus);
        Assert.Equal(CableMark.ActiveCable(10, UsbBus.Usb3), read);
        Assert.Equal("10 m USB 3 active cable", read.ToString());
    }

    // #274: the kind of a device is optional and left out for hubs, ports and controllers; older readers ignore it, so
    // the format stays 1.
    [Fact]
    public void TheDeviceKindRoundTripsAndIsLeftOutWhereThereIsNone()
    {
        var webcam = Device("WEBCAM") with { DeviceKind = UsbDeviceKind.CameraAndAudio };
        var setup = Minimal() with { Controllers = [Controller("C1", Hub("ROOT", webcam, Device("STICK") with { DeviceKind = UsbDeviceKind.Unknown }))] };

        var json = setup.ToJson();
        var read = SetupFile.FromJson(json);

        Assert.Contains("\"device_kind\": \"camera_and_audio\"", json);
        Assert.Contains("\"device_kind\": \"unknown\"", json);
        Assert.Equal(2, json.Split("device_kind").Length - 1);
        Assert.Equal(1, read.FormatVersion);
        Assert.Equal([UsbDeviceKind.CameraAndAudio, UsbDeviceKind.Unknown],
            Flatten(read.Controllers).Where(node => node.Kind == UsbNodeKind.Device).Select(node => node.DeviceKind));
    }

    // #230: the company, room and licensed email are optional; the format stays 1 because older readers ignore them.
    private static SetupFile Minimal() => new("0.9.0-test", new DateOnly(2026, 11, 13), new ComputerIdentity("Dell Inc.", "Latitude 7450"),
        [], [], new Dictionary<string, CableMark>(), null, []);

    [Fact]
    public void CompanyRoomAndLicensedEmailRoundTrip()
    {
        var setup = Minimal() with { CompanyName = "Acme AB", RoomName = "Room 4.12", LicensedTo = "test@example.com" };

        var json = setup.ToJson();
        var read = SetupFile.FromJson(json);

        Assert.Contains("\"company_name\": \"Acme AB\"", json);
        Assert.Contains("\"room_name\": \"Room 4.12\"", json);
        Assert.Contains("\"licensed_to\": \"test@example.com\"", json);
        Assert.Equal(("Acme AB", "Room 4.12", "test@example.com"), (read.CompanyName, read.RoomName, read.LicensedTo));
        Assert.Equal(1, read.FormatVersion);
    }

    [Fact]
    public void CompanyRoomAndLicensedEmailAreOmittedWhenEmpty()
    {
        var json = Minimal().ToJson();

        Assert.DoesNotContain("company_name", json);
        Assert.DoesNotContain("room_name", json);
        Assert.DoesNotContain("licensed_to", json);
    }

    [Fact]
    public void AnOldFileWithoutCompanyRoomOrEmailStillLoads()
    {
        // As written before #230.
        const string json = """
            {
              "format_version": 1,
              "app_version": "0.8.0",
              "date": "2026-11-03",
              "computer": {
                "manufacturer": "Dell Inc.",
                "model": "Latitude 7450"
              },
              "checked_profiles": [],
              "controllers": [],
              "marks": {},
              "results": []
            }
            """;

        var read = SetupFile.FromJson(json);

        Assert.Equal((null, null, null), (read.CompanyName, read.RoomName, read.LicensedTo));
        Assert.Equal("Latitude 7450", read.Computer.Model);
    }

    [Fact]
    public void ANewerFormatIsRefused()
    {
        Assert.Throws<NotSupportedException>(() => SetupFile.FromJson("{\"format_version\": 2}"));
        Assert.Throws<NotSupportedException>(() => SetupFile.FromJson("{\"format_version\": \"one\"}"));
        Assert.Throws<NotSupportedException>(() => SetupFile.FromJson("[]"));
    }

    private static IEnumerable<UsbNode> Flatten(IEnumerable<UsbNode> nodes) => nodes.SelectMany(node => Flatten(node.Children).Prepend(node));
}
