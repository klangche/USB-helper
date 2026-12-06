using UsbHelper.Core.Database;
using UsbHelper.Core.Detection;
using UsbHelper.Core.Diagnostics;
using static UsbHelper.Core.Tests.Detection.TestTree;

namespace UsbHelper.Core.Tests.Database;

public class ComputerProfileExportTests
{
    private static readonly ComputerIdentity Computer = new("Dell Inc.", "Latitude \"7450\"", "Intel(R) Core(TM) Ultra 7 165U", "test-platform");

    // Two controllers; the first has a hub with a keyboard.
    private static readonly IReadOnlyList<UsbNode> Tree =
        [Controller("C1", Hub("ROOT1", Hub("HUB", Device("KEYBOARD")), null, null)), Controller("C2", Hub("ROOT2", (UsbNode?)null))];

    private static string Export(ComputerIdentity computer, int? displays = 2) =>
        ComputerProfileExport.ToYaml(computer, Tree, displays, "1.2.3", new DateOnly(2026, 10, 30));

    [Fact]
    public void ExportLoadsAsAnUnverifiedComputerWithTheComputedId()
    {
        using var db = new TestDatabase().Write("computers/export.yaml", Export(Computer));

        var computer = Assert.Single(db.Load().Computers);

        Assert.Equal(ComputerProfileId.From("Dell Inc.", "Latitude \"7450\""), computer.Key);
        Assert.Equal("Dell Inc.", computer.Value.Find("manufacturer")!.Scalar);
        Assert.Equal("Latitude \"7450\"", computer.Value.Find("model")!.Scalar);
        Assert.Equal("Intel(R) Core(TM) Ultra 7 165U", computer.Value.Find("chip")!.Scalar);
        Assert.Equal("unverified", computer.Value.Find("verification.status")!.Scalar);
        Assert.Equal(ValueKind.Null, computer.Value.Find("displays.max_external")!.Kind);
        Assert.Equal("test", computer.Value.Platform);
        Assert.Equal("platform", computer.Value.Chip);
    }

    [Fact]
    public void ExportInheritsTheChipsFacts()
    {
        using var db = new TestDatabase()
            .Write("base.yaml", TestDatabase.Base.Replace("unverified", "partial"))
            .Write(TestDatabase.PlatformFile, TestDatabase.Platform.Replace("built_in_hub_levels: 0", "built_in_hub_levels: 1") + "\nverification:\n  status: partial\n")
            .Write("computers/export.yaml", Export(Computer));

        var computer = db.Load().Computers.Values.Single();

        Assert.DoesNotContain("limits:", Export(Computer));
        Assert.DoesNotContain("built_in_hub_levels", Export(Computer));
        Assert.Equal(1L, computer.Find("built_in_hub_levels")!.Scalar);
        Assert.Equal(TestDatabase.PlatformFile, computer.Find("built_in_hub_levels")!.File);
        // Tiers count the built-in hub levels: the keyboard behind one hub is on tier 4.
        Assert.Equal(4, DiagnosticEvaluator.Evaluate(Tree, computer, [], externalDisplays: 0).Tiers.Actual);
    }

    [Fact]
    public void NotesSayWhatWasDetected()
    {
        using var db = new TestDatabase().Write("computers/export.yaml", Export(Computer));

        var notes = db.Load().Computers.Values.Single().Find("notes")!.Items.Select(item => (string)item.Scalar!).ToList();

        Assert.Contains("Exported by USB-helper 1.2.3 on 2026-10-30.", notes);
        Assert.Contains("Detected: USB controllers: 2, external hubs: 1, active external displays: 2.", notes);
        Assert.Contains("USB controller 1: root hub ports: 3.", notes);
        Assert.Contains("USB controller 2: root hub ports: 1.", notes);
    }

    // Windows names controllers in the user's language; the notes are for the developers and stay in English.
    [Fact]
    public void ControllersAreLabelledInEnglishNotByTheirWindowsName()
    {
        var swedish = new UsbNode("C1", UsbNodeKind.Controller, "USB-styrenhet (Universal Serial Bus)", [Hub("ROOT1", null, null)]);

        var yaml = ComputerProfileExport.ToYaml(Computer, [swedish], 0, "1.2.3", new DateOnly(2026, 10, 31));

        Assert.Contains("USB controller 1: root hub ports: 2.", yaml);
        Assert.DoesNotContain("styrenhet", yaml);
    }

    [Fact]
    public void UnknownValuesAreSaidToBeUnknown()
    {
        var yaml = Export(Computer with { Chip = null }, displays: null);

        Assert.Contains("chip: null", yaml);
        Assert.Contains("active external displays: unknown.", yaml);
    }

    [Fact]
    public void UnknownPlatformIsLeftForTheDeveloperToChoose()
    {
        var yaml = Export(Computer with { Platform = null });

        Assert.Contains("platform: null", yaml);
        Assert.Contains("chip_family: null", yaml);
        Assert.Contains("# Choose 'platform' (a file in v4/platforms/ on the database branch) and 'chip_family' (one of its chips).", yaml);
        using var db = new TestDatabase().Write("computers/export.yaml", yaml);
        Assert.Equal(["Field 'platform' is required and must be text.", "Field 'chip_family' is required and must be text."],
            db.LoadErrors().Select(error => error.Message));
    }

    // Reported names come from firmware and drivers: any character must still give a file that loads unchanged.
    [Theory]
    [InlineData("a\nb")]
    [InlineData("a\r\nb")]
    [InlineData("a\0b")]
    [InlineData("a\u0085b")]
    [InlineData("a\u2028b\u2029c")]
    [InlineData("\uFEFFa\tb\u007F")]
    [InlineData("C:\\path\\ \"quoted\" # not a comment: 'x'")]
    [InlineData(" spaces  around ")]
    public void AnyReportedTextLoadsUnchanged(string text)
    {
        using var db = new TestDatabase().Write("computers/export.yaml", Export(Computer with { Model = text, Chip = text }));

        var computer = db.Load().Computers.Values.Single();

        Assert.Equal(text, computer.Find("model")!.Scalar);
        Assert.Equal(text, computer.Find("chip")!.Scalar);
    }

    [Theory]
    [InlineData("Dell Inc.", "Latitude 7450", "Dell-Inc.-Latitude-7450.yaml")]
    [InlineData("LENOVO", "21ML/0035:MX", "LENOVO-21ML-0035-MX.yaml")]
    [InlineData("Apple Inc.", "MacBookPro18,2", "Apple-Inc.-MacBookPro18-2.yaml")]
    [InlineData("!!", "??", "computer.yaml")]
    public void FileNameIsManufacturerAndModel(string manufacturer, string model, string fileName)
    {
        Assert.Equal(fileName, ComputerProfileExport.FileName(new ComputerIdentity(manufacturer, model)));
    }

    // #525: what the computer measures about itself goes into its file, and the file loads in the real v4 database.
    [Fact]
    public void AMacsFileHasItsMeasuredHubTierLimitAndSystem()
    {
        IReadOnlyList<UsbNode> mac = [.. Tree.Select(controller => controller with { TierLimit = 6 })];
        var yaml = ComputerProfileExport.ToYaml(new ComputerIdentity("Apple Inc.", "Mac14,6", "Apple M2 Max", "macos-apple-silicon"), mac, 1, "1.2.3",
            new DateOnly(2026, 12, 6), "macOS 26.2");

        var computer = LoadInRealV4(yaml);

        Assert.Equal(1L, computer.Find("computer_hubs")!.Scalar);
        var notes = computer.Find("notes")!.Items.Select(item => (string)item.Scalar!).ToList();
        Assert.Contains("USB controller 1: root hub ports: 3, tier limit 6 (measured).", notes);
        Assert.Contains("Operating system: macOS 26.2.", notes);
    }

    // On Windows only the ports with a device are seen: an empty port behind an internal hub is not, so the count is a
    // note, never computer_hubs (#565 review).
    [Fact]
    public void AWindowsFileNotesTheHubsItSawButDoesNotClaimThem()
    {
        var inside = Hub("INTERNAL", (UsbNode?)null);
        var rootHub = Hub("ROOT1", Device("MOUSE") with { InLocalMachine = false }, inside);
        rootHub = rootHub with { Children = [rootHub.Children[0], rootHub.Children[1] with { UserConnectable = false }] };
        var yaml = ComputerProfileExport.ToYaml(new ComputerIdentity("ASUSTeK COMPUTER INC.", "ExpertBook B5402", "Intel Core i7", "windows-intel"),
            [Controller("C1", rootHub)], 0, "1.2.3", new DateOnly(2026, 12, 6), "Windows 10.0.26100");

        var computer = LoadInRealV4(yaml);

        Assert.DoesNotContain("computer_hubs", yaml, StringComparison.Ordinal);
        var notes = computer.Find("notes")!.Items.Select(item => (string)item.Scalar!).ToList();
        Assert.Contains("Hubs inside the computer in front of the ports with a device: 0 (measured; ports without a device were not seen).", notes);
        Assert.Contains("Operating system: Windows 10.0.26100.", notes);
    }

    // A controller without a tier limit: the controllers do not agree, so no value, as the window's computer line.
    [Fact]
    public void AMacWithAControllerWithoutATierLimitClaimsNoHubs()
    {
        IReadOnlyList<UsbNode> mixed = [Tree[0] with { TierLimit = 6 }, Tree[1]];

        Assert.Null(ComputerProfileExport.TierLimitHubs(mixed));
    }

    [Fact]
    public void NothingMeasuredKeepsTheChipsValue()
    {
        Assert.DoesNotContain("computer_hubs", Export(Computer));
    }

    // Owner, 2026-12-03: a computer file carries facts about the computer only, never the machine's name.
    [Fact]
    public void TheMachinesNameIsNotInTheFile()
    {
        Assert.DoesNotContain("DESK-LINUS-1", Export(Computer with { MachineName = "DESK-LINUS-1" }), StringComparison.OrdinalIgnoreCase);
    }

    private static ResolvedProfile LoadInRealV4(string yaml)
    {
        var files = Directory.EnumerateFiles(RealDatabaseV4Tests.Folder(), "*.yaml", SearchOption.AllDirectories)
            .ToDictionary(path => Path.GetRelativePath(RealDatabaseV4Tests.Folder(), path).Replace('\\', '/'), File.ReadAllText);
        files["computers/export/export.yaml"] = yaml;
        var before = HardwareDatabase.LoadV4(files.Where(file => file.Key != "computers/export/export.yaml").ToDictionary()).Computers.Keys.ToHashSet();
        return HardwareDatabase.LoadV4(files).Computers.Single(computer => !before.Contains(computer.Key)).Value;
    }
}
