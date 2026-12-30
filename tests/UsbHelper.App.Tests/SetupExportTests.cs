using System.IO.Compression;
using System.Text;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using UsbHelper.App.Licensing;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.Detection;
using UsbHelper.Core.Diagnostics;
using UsbHelper.Core.Export;
using UsbHelper.Core.Topology;
using static UsbHelper.App.Tests.Licensing.UnlockCodeTests;

namespace UsbHelper.App.Tests;

// #135: File > Export full setup saves one zip with setup.json, tree.txt, screenshot.png and log.txt.
public class SetupExportTests
{
    private static readonly DateTime Created = new(2026, 11, 3, 9, 30, 0);
    private const string Version = "0.6.0-test";
    private static readonly byte[] Png = [0x89, (byte)'P', (byte)'N', (byte)'G'];

    private static UsbNode Device(string id) => new(id, UsbNodeKind.Device, id, []);

    private static UsbNode Port(string hubId, int number, UsbNode? child) =>
        new($"{hubId}|port{number}", UsbNodeKind.Port, $"Port {number}", child == null ? [] : [child]) { PortNumber = number };

    private static UsbNode Hub(string id, params UsbNode?[] ports) =>
        new(id, UsbNodeKind.Hub, id, ports.Select((child, index) => Port(id, index + 1, child)).ToList());

    // A known fake setup: a dock on a USB-C port with a keyboard and a DisplayLink adapter, and a mouse.
    private static IReadOnlyList<UsbNode> Desk()
    {
        var root = Hub("ROOT", Hub("DOCK", Device("KEYBOARD") with { VendorId = 0x046D, ProductId = 0xC31C, DeviceKind = UsbDeviceKind.Neither },
            Device("DL") with { VendorId = UsbNode.DisplayLinkVendorId, ProductId = 0x6006, DeviceKind = UsbDeviceKind.Unknown }),
            Device(@"USB\VID_046D&PID_C077\SERIAL123") with { Name = "USB Mouse", DeviceKind = UsbDeviceKind.Neither });
        root = root with { Children = [root.Children[0] with { UsbC = true, UserConnectable = true }, root.Children[1] with { UserConnectable = true }] };
        return [new UsbNode("C1", UsbNodeKind.Controller, "Intel USB 3.2 controller", [root])];
    }

    private static IReadOnlyList<DisplayMonitor> Monitors() =>
        [new("PANEL", null, MonitorOutput.Internal), new("DELL", "DELL U2723QE", MonitorOutput.Hdmi)];

    private static MainViewModel NewViewModel(EventLog? log = null) =>
        new(DatabaseFolder.Load("Dell Inc.", "Latitude 7450", status: "verified"), [],
            new ComputerIdentity("Dell Inc.", "Latitude 7450", Platform: "os-p"), Monitors, log)
        {
            IncludeThisComputer = true, // Off at every start.
        };

    // The known fake setup as the user left it: the computer profile checked, the dock's cable marked and a room entered.
    private static MainViewModel KnownSetup(EventLog? log = null)
    {
        var viewModel = NewViewModel(log);
        viewModel.RoomName = "Room 4.12";
        viewModel.Load(Desk());
        viewModel.Computers.Single().IsChecked = true;
        All(viewModel.Roots).Single(item => item.Id == "DOCK").Mark = CableMark.OfHubs(1);
        return viewModel;
    }

    // Loads a setup.json as a fake detector would deliver it, with the same profiles checked, the same marks and room.
    private static MainViewModel LoadSetup(SetupFile setup)
    {
        var viewModel = new MainViewModel(DatabaseFolder.Load("Dell Inc.", "Latitude 7450", status: "verified"), [], setup.Computer,
            () => setup.Displays);
        viewModel.IncludeThisComputer = true; // Off at every start.
        viewModel.RoomName = setup.RoomName ?? "";
        viewModel.Load(setup.Controllers);
        foreach (var option in viewModel.OperatingSystems.Concat(viewModel.Computers))
        {
            option.IsChecked = setup.CheckedProfiles.Contains(option.Profile.Id);
        }
        foreach (var (port, mark) in setup.Marks)
        {
            All(viewModel.Roots).Single(item => item.PortId == port).Mark = mark;
        }
        return viewModel;
    }

    private static Dictionary<string, byte[]> Export(MainViewModel viewModel)
    {
        using var zip = new MemoryStream();
        viewModel.Export(zip, ExportParts.All, Png, Created, Version);
        zip.Position = 0;
        using var archive = new ZipArchive(zip, ZipArchiveMode.Read);
        return archive.Entries.ToDictionary(entry => entry.FullName, entry =>
        {
            using var content = new MemoryStream();
            entry.Open().CopyTo(content);
            return content.ToArray();
        });
    }

    private static string Text(byte[] bytes) => Encoding.UTF8.GetString(bytes);

    [Fact]
    public void TheZipHasTheFiveFiles()
    {
        var log = new EventLog();
        var viewModel = KnownSetup(log);

        var files = Export(viewModel);

        Assert.Equal(["setup.json", "screenshot.png"], files.Keys);
        // One full JSON (owner 2026-12-22): the tree and the log are inside it, and it still loads as a setup.
        SetupFile.FromJson(Text(files["setup.json"]));
        var json = System.Text.Json.Nodes.JsonNode.Parse(Text(files["setup.json"]))!;
        Assert.Equal(TreeText.Render(viewModel.Roots[0]), (string?)json["tree"]);
        Assert.Equal(Png, files["screenshot.png"]);
        Assert.Contains("Tree:", (string?)json["log"]);
        Assert.Contains(log.Entries, entry => entry.Text == "Exported setup.json, screenshot.png");
    }

    // With the report key the JSON is encrypted, so the ticked tree and log are also written on their own.
    [Fact]
    public void WithTheReportKeyTheJsonIsEncryptedAndStillOpens()
    {
        var viewModel = KnownSetup();
        viewModel.ReportFileKey = new byte[32];

        var files = Export(viewModel);

        Assert.Equal(["setup.json", "tree.txt", "screenshot.png", "log.txt"], files.Keys);
        Assert.DoesNotContain("KEYBOARD", Text(files["setup.json"]), StringComparison.Ordinal);
        var other = NewViewModel();
        other.ReportFileKey = new byte[32];
        Assert.Null(other.OpenFile("setup.json", Text(files["setup.json"])));
    }

    // #232: unlocked, the zip also holds the PDF report, with or without a room name.
    private static MainViewModel Unlocked(string room)
    {
        var log = new EventLog();
        var settings = new SettingsViewModel();
        var entitlements = new CodeEntitlements(TestKeys, settings, log);
        Assert.Equal(UnlockResult.Unlocked, entitlements.Unlock(TestEmail, TestCode));
        var viewModel = new MainViewModel(DatabaseFolder.Load("Dell Inc.", "Latitude 7450", status: "verified"), [],
            new ComputerIdentity("Dell Inc.", "Latitude 7450", Platform: "os-p"), Monitors, log, settings, entitlements);
        viewModel.IncludeThisComputer = true; // Off at every start.
        viewModel.RoomName = room;
        viewModel.Load(Desk());
        return viewModel;
    }

    private static string PdfText(byte[] pdf)
    {
        using var document = PdfDocument.Open(pdf);
        return string.Join("\n", document.GetPages().Select(page => ContentOrderTextExtractor.GetText(page)));
    }

    [Theory]
    [InlineData("Room 4.12", "Room 4.12")]
    [InlineData("", "Room: not entered")]
    public void UnlockedTheZipAlsoHasTheReport(string room, string header)
    {
        var files = Export(Unlocked(room));

        Assert.Equal(["setup.json", "screenshot.png", "report.pdf"], files.Keys);
        var text = PdfText(files["report.pdf"]);
        Assert.Contains(header, text);
        Assert.Contains($"Licensed to {TestEmail}", text);
    }

    // The zip never fails because of the PDF: without it, the other four files are written and the log says why.
    [Fact]
    public void AReportThatCannotBeMadeLeavesTheOtherFiles()
    {
        var viewModel = Unlocked("Room 4.12");
        viewModel.WriteReport = (_, _) => throw new InvalidOperationException("broken font");

        var files = Export(viewModel);

        Assert.Equal(["setup.json", "screenshot.png"], files.Keys);
        Assert.Contains("PDF report could not be made: broken font", (string?)System.Text.Json.Nodes.JsonNode.Parse(Text(files["setup.json"]))!["log"]);
    }

    // Owner 2026-12-21: the visual overview is gone, the PDF shows the tier ruler on its tree.
    [Fact]
    public void TheReportHasNoOverviewPage()
    {
        var files = Export(Unlocked("Room 4.12"));

        Assert.DoesNotContain("overview.png", files.Keys);
        Assert.DoesNotContain("Visual overview", PdfText(files["report.pdf"]));
    }

    [Fact]
    public void LockedTheZipHasNoReport()
    {
        Assert.DoesNotContain("report.pdf", Export(KnownSetup()).Keys);
    }

    // #186: exports on the same day must not overwrite each other; the room or system name tells them apart.
    [Fact]
    public void TheFileNameHasTheDateAndTimeAndNoRoomWhenNoneIsEntered()
    {
        var viewModel = NewViewModel();

        Assert.Equal("usb-helper_2026-11-03_18.02.zip", viewModel.SaveFileName(ExportParts.All, new DateTime(2026, 11, 3, 18, 2, 41)));
        viewModel.RoomName = "   ";
        Assert.Equal("usb-helper_2026-11-03_18.02.zip", viewModel.SaveFileName(ExportParts.All, new DateTime(2026, 11, 3, 18, 2, 41)));
    }

    [Fact]
    public void TheFileNameHasTheRoomOrSystemName()
    {
        var viewModel = NewViewModel();
        viewModel.RoomName = " Room 4.12 ";

        Assert.Equal("Room 4.12_2026-11-03_09.05.zip", viewModel.SaveFileName(ExportParts.All, new DateTime(2026, 11, 3, 9, 5, 7)));
    }

    [Fact]
    public void CharactersNotAllowedInFileNamesBecomeDashes()
    {
        var viewModel = NewViewModel();
        viewModel.RoomName = "B2/Lab:3*?\"<>|\t";

        Assert.Equal("B2-Lab-3-------_2026-11-03_09.05.zip", viewModel.SaveFileName(ExportParts.All, new DateTime(2026, 11, 3, 9, 5, 7)));
    }

    [Fact]
    public void SetupJsonHoldsWhatWasFoundWithoutSerialNumbers()
    {
        var known = KnownSetup();
        var setup = SetupFile.FromJson(Text(Export(known)["setup.json"]));

        Assert.Equal(Version, setup.AppVersion);
        Assert.Equal(new ComputerIdentity("Dell Inc.", "Latitude 7450", Platform: "os-p"), setup.Computer);
        Assert.Equal(["os-p", known.Computers.Single().Profile.Id], setup.CheckedProfiles);
        Assert.Equal(Monitors().Select(monitor => (monitor.Name, monitor.Output)), setup.Displays!.Select(monitor => (monitor.Name, monitor.Output)));
        Assert.Single(setup.Marks);
        Assert.Equal(3, setup.Results.Count); // The two checked profiles, then this computer, measured (#368).
        Assert.EndsWith(", measured", setup.Results[^1].Label, StringComparison.Ordinal);
        Assert.Equal(known.Computers.Single().Label, setup.Results[1].Label); // #538: the export keeps the full name.
        Assert.Equal($"{known.Computers.Single().Profile.Id} (computers/c.yaml)", setup.ComputerProfile); // #538: the profile used.
        Assert.Contains(setup.Results.SelectMany(result => result.Findings), finding => finding.Kind == FactKind.Unknown);
        Assert.DoesNotContain("SERIAL123", Text(Export(KnownSetup())["setup.json"]));
    }

    // Owner 2026-12-22: the raw system data is inside the one JSON, and the JSON still loads as a setup.
    [Fact]
    public void TheFullJsonHoldsTheDiagnosticsWhenGiven()
    {
        using var buffer = new MemoryStream();

        KnownSetup().WriteReportJson(buffer, "export", "", "", Created, diagnostics: "{\"schema_version\":1,\"sections\":{}}");

        var json = Text(buffer.ToArray());
        Assert.Equal(1, (int?)System.Text.Json.Nodes.JsonNode.Parse(json)!["diagnostics"]!["schema_version"]);
        SetupFile.FromJson(json);
    }

    // Owner 2026-12-22: the machine name often holds a person's name, so the full JSON leaves it out.
    [Fact]
    public void SetupJsonLeavesOutTheMachineName()
    {
        var viewModel = new MainViewModel(null, [], new ComputerIdentity("Dell Inc.", "Latitude 7450", MachineName: "DESK-5CG1234XYZ"), Monitors);
        viewModel.IncludeThisComputer = true; // Off at every start.
        viewModel.Load(Desk());

        var json = Text(Export(viewModel)["setup.json"]);

        Assert.Null(SetupFile.FromJson(json).Computer.MachineName);
        Assert.DoesNotContain("DESK-5CG1234XYZ", json, StringComparison.Ordinal);
    }

    [Fact]
    public void SetupJsonRoundTripsIntoATreeThatEvaluatesTheSame()
    {
        var exported = SetupFile.FromJson(Text(Export(KnownSetup())["setup.json"]));

        var again = SetupFile.FromJson(Text(Export(LoadSetup(exported))["setup.json"]));

        // The log inside the file has timestamps; the round trip is about the setup.
        Assert.Equal((exported with { Log = null }).ToJson(), (again with { Log = null }).ToJson());
    }

    // A reported setup becomes a test case: its setup.json is loaded as fake detector input.
    [Fact]
    public void AReportedSetupLoadsAsATestCase()
    {
        var setup = SetupFile.FromJson(Golden("golden-setup.json"));

        var viewModel = LoadSetup(setup);

        Assert.Equal(Golden("golden-tree.txt"), Normalize(TreeText.Render(viewModel.Roots[0], setup.CompanyName, setup.RoomName, setup.LicensedTo)));
    }

    // #826: a real MacBook Pro M1 Max setup from "Report this machine", without the company, licence and machine name.
    [Fact]
    public void ARealMacSetupLoadsAsATestCase()
    {
        var setup = SetupFile.FromJson(Golden("macbook-pro-m1-max/setup.json"));

        var viewModel = LoadSetup(setup);

        Assert.Equal("MacBookPro18,2", setup.Computer.Model);
        // The test's database names the computer and judges the devices, so only the tree below it is compared, without the verdicts.
        static string Below(string tree) => string.Join("\n", Normalize(tree).Split('\n').Skip(1).Select(line => line.Split(" - ")[0]));
        Assert.Equal(Below(Golden("macbook-pro-m1-max/tree.txt")), Below(TreeText.Render(viewModel.Roots[0])));
    }

    [Fact]
    public void AnExportOfTheKnownSetupMatchesTheGoldenFiles()
    {
        var files = Export(KnownSetup());

        // #523: the host system is the machine running the test, so it is checked apart and left out of the comparison.
        var loaded = SetupFile.FromJson(Text(files["setup.json"]));
        // The full JSON leaves the room out (owner 2026-12-22), so the golden file's room is put back for the comparison.
        var setup = Normalize((loaded with { Tree = null, Log = null, RoomName = "Room 4.12" }).ToJson());
        Assert.False(string.IsNullOrWhiteSpace(loaded.HostOs));
        Assert.Equal(Golden("golden-setup.json"), System.Text.RegularExpressions.Regex.Replace(setup, @"\n  ""host_os"": "".*"",", ""));
        var tree = (string?)System.Text.Json.Nodes.JsonNode.Parse(Text(files["setup.json"]))!["tree"];
        Assert.Equal(Golden("golden-tree.txt").Replace("Room: Room 4.12\n\n", "", StringComparison.Ordinal), Normalize(tree!));
    }

    [Fact]
    public void ExportSetupIsOnlyOfferedOnceTheTreeIsRead()
    {
        var viewModel = NewViewModel();
        Assert.False(viewModel.ExportSetupCommand.CanExecute(null));

        viewModel.Load(Desk());

        Assert.True(viewModel.ExportSetupCommand.CanExecute(null));
    }

    // Git may check the golden files out with CRLF on Windows.
    private static string Normalize(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd('\n');

    private static string Golden(string name) => Normalize(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Setup", name)));

    private static IEnumerable<NodeViewModel> All(IEnumerable<NodeViewModel> items) => items.SelectMany(item => All(item.Children).Prepend(item));
}
