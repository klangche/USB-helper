using UsbHelper.App.Licensing;
using UsbHelper.App.Resources;
using UsbHelper.App.Settings;
using UsbHelper.App.Update;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.Database;
using UsbHelper.Core.Detection;
using UsbHelper.Core.Diagnostics;
using static UsbHelper.App.Tests.Licensing.UnlockCodeTests;

namespace UsbHelper.App.Tests;

/// <summary>
/// Custom as a v4 philosophy (#401): custom-&lt;YYYY-MM-DD&gt;.yaml next to settings.json, the newest used; the v3
/// custom.yaml is kept, never changed, and judged as before until a v4 version exists.
/// </summary>
public sealed class CustomV4Tests : IDisposable
{
    private readonly string folder = Path.Combine(Directory.CreateTempSubdirectory("usb-helper-custom4-").FullName, "USB-helper");

    public CustomV4Tests() => Directory.CreateDirectory(folder);

    public void Dispose() => Directory.Delete(Path.GetDirectoryName(folder)!, recursive: true);

    private static string Custom(string date, int max) => $"""
        name: Custom  # the name in the menu
        selectable: true  # true: it can be picked in the menu
        proav: 0  # general purpose
        signed off:  # who approves this version
          by: Me  # who approves it
          date: {date}  # YYYY-MM-DD
        counts: tiers  # USB tiers
        limits:  # the numbers
          tiers:  # what 'tiers' may reach
            max: {max}  # a fault above this
        """;

    // The window's actions; keeps the Custom editor it is asked to open.
    private sealed class FakeWindow : IMainWindowActions
    {
        public CustomGuideViewModel? Editor { get; private set; }

        public void ShowCustomGuide(CustomGuideViewModel editor) => Editor = editor;

        public PhilosophyWizardViewModel? Wizard { get; private set; }

        public void ShowPhilosophyWizard(PhilosophyWizardViewModel wizard) => Wizard = wizard;

        public void ExportProfile() { }

        public void ExportLog() { }

        public void ShowSettings() { }

        public void ShowUnlock() { }

        public void ShowAbout() { }

        public void Exit() { }

        public void ExportSetup() { }

        public void ExportPdf() { }

        public void ConfirmRefresh() { }

        public void CopyText(string text) { }
    }

    private (MainViewModel Window, EventLog Log) Start(bool unlock = true)
    {
        var log = new EventLog();
        var settings = SettingsViewModel.Load(new SettingsFile(Path.Combine(folder, "settings.json")), log);
        var entitlements = new CodeEntitlements(TestKeys, settings, log);
        if (unlock)
        {
            Assert.Equal(UnlockResult.Unlocked, entitlements.Unlock(TestEmail, TestCode));
        }
        var database = DatabaseFormats.Read(4, EmbeddedDatabase.Files()[4]);
        return (new MainViewModel(database, [], new ComputerIdentity("", "", Platform: "windows-intel"), log: log, settings: settings, entitlements: entitlements), log);
    }

    private static Guide? CustomGuideOf(MainViewModel window) => window.Guides.Single(option => option.IsCustom).Guide;

    [Fact]
    public void TheNewestDatedFileIsCustomAndTheOldCustomYamlIsKept()
    {
        File.WriteAllText(Path.Combine(folder, "custom-2026-12-01.yaml"), Custom("2026-12-01", 6));
        File.WriteAllText(Path.Combine(folder, "custom-2026-12-05.yaml"), Custom("2026-12-05", 5));
        File.WriteAllText(Path.Combine(folder, "custom.yaml"), "the old Custom, never touched");

        var (window, log) = Start();

        var custom = CustomGuideOf(window)!;
        Assert.Equal("custom-2026-12-05.yaml", custom.File);
        Assert.Contains(log.Entries, entry => entry.Text == "Custom: using custom-2026-12-05.yaml (signed off 2026-12-05 by Me); 1 older version kept: custom-2026-12-01.yaml");
        Assert.Equal("the old Custom, never touched", File.ReadAllText(Path.Combine(folder, "custom.yaml")));
    }

    // A dated file with a problem is not used; the log says which, and the old custom.yaml is judged as before.
    [Fact]
    public void ABrokenDatedFileFallsBackToTheOldCustomYaml()
    {
        File.WriteAllText(Path.Combine(folder, "custom-2026-12-01.yaml"), Custom("2026-12-02", 6));
        var (first, _) = Start();
        Assert.Null(CustomGuideOf(first));

        var old = CustomGuide.Blank(DatabaseFormats.Read(4, EmbeddedDatabase.Files()[4]));
        File.WriteAllText(Path.Combine(folder, "custom.yaml"), old);
        var (window, log) = Start();

        Assert.Equal(CustomGuide.FileName, CustomGuideOf(window)!.File);
        Assert.Contains(log.Entries, entry => entry.Text.StartsWith("Custom guide not used: custom-2026-12-01.yaml has 1 problem(s)", StringComparison.Ordinal));
        Assert.Equal(old, File.ReadAllText(Path.Combine(folder, "custom.yaml")));
    }

    // Review of #420: the v4 Custom stays in use after the text editor saves custom.yaml, as at every start.
    [Fact]
    public void SavingTheOldCustomYamlKeepsTheDatedFileInUse()
    {
        File.WriteAllText(Path.Combine(folder, "custom-2026-12-01.yaml"), Custom("2026-12-01", 6));
        var (window, log) = Start();
        var view = new FakeWindow();
        window.Window = view;

        window.EditCustomGuideCommand.Execute(null);
        view.Editor!.SaveCommand.Execute(null);

        Assert.True(File.Exists(Path.Combine(folder, "custom.yaml")));
        Assert.Equal("custom-2026-12-01.yaml", CustomGuideOf(window)!.File);
        Assert.Equal("custom-2026-12-01.yaml", window.Guide!.File);
        Assert.Contains(log.Entries, entry => entry.Text.StartsWith("Custom stays custom-2026-12-01.yaml", StringComparison.Ordinal));
    }

    // Locked, Custom is hidden and its files are not read.
    [Fact]
    public void LockedTheDatedFilesAreNotRead()
    {
        File.WriteAllText(Path.Combine(folder, "custom-2026-12-01.yaml"), Custom("2026-12-01", 6));

        var (window, log) = Start(unlock: false);

        Assert.DoesNotContain(window.Guides, option => option.IsCustom);
        Assert.DoesNotContain(log.Entries, entry => entry.Text.StartsWith("Custom: using", StringComparison.Ordinal));
    }

    // A database update checks Custom again, and the dated file is still the one used.
    [Fact]
    public void ADatabaseUpdateStillPrefersTheDatedFile()
    {
        File.WriteAllText(Path.Combine(folder, "custom-2026-12-01.yaml"), Custom("2026-12-01", 6));
        File.WriteAllText(Path.Combine(folder, "custom.yaml"), CustomGuide.Blank(DatabaseFormats.Read(4, EmbeddedDatabase.Files()[4])));
        var (window, _) = Start();

        window.ReplaceDatabase(DatabaseFormats.Read(4, EmbeddedDatabase.Files()[4]), new DatabaseVersion(new string('b', 40), DateTimeOffset.UnixEpoch, BuiltIn: false));

        Assert.Equal("custom-2026-12-01.yaml", CustomGuideOf(window)!.File);
    }

    // Only dated names are versions: a save's .tmp, an undated name and the old file are not.
    [Fact]
    public void OnlyDatedFilesNextToTheSettingsAreRead()
    {
        foreach (var name in new[] { "custom-2026-12-01.yaml", "custom-2026-12-02.yaml.tmp", "custom-latest.yaml", "custom.yaml" })
        {
            File.WriteAllText(Path.Combine(folder, name), "x");
        }

        Assert.Equal(["custom-2026-12-01.yaml"], new CustomGuideFile(Path.Combine(folder, "custom.yaml")).ReadVersions().Keys);
    }

    // The wizard's Save as Custom (#403): a dated file next to the settings, used at once and at the next start; the old
    // custom.yaml is never changed.
    [Fact]
    public void TheWizardSavesANewDatedCustomThatIsUsed()
    {
        File.WriteAllText(Path.Combine(folder, "custom-2026-12-01.yaml"), Custom("2026-12-01", 6));
        File.WriteAllText(Path.Combine(folder, "custom.yaml"), "the old Custom, never touched");
        var (window, log) = Start();
        var view = new FakeWindow();
        window.Window = view;
        window.Guides.Single(option => option.IsCustom).EditCommand!.Execute(null);
        var wizard = view.Wizard!;
        (wizard.IsManufacturer, wizard.Name, wizard.Tiers) = (false, "Mine", true);
        wizard.Limit("tiers").Max = "5";
        (wizard.SignBy, wizard.SignDate) = ("Me", "2026-12-07");
        wizard.SaveCommand.Execute(null);

        Assert.True(File.Exists(Path.Combine(folder, "custom-2026-12-07.yaml")), wizard.Status);
        Assert.Equal("custom-2026-12-07.yaml", window.Guide!.File);
        Assert.Equal("Mine", CustomGuideOf(window)!.Name);
        Assert.Contains(log.Entries, entry => entry.Text == "Custom guide saved to custom-2026-12-07.yaml by the philosophy wizard");
        Assert.Equal("the old Custom, never touched", File.ReadAllText(Path.Combine(folder, "custom.yaml")));
        Assert.Equal("custom-2026-12-07.yaml", CustomGuideOf(Start().Window)!.File);
    }

    // A save the database cannot read is not written; the wizard says why.
    [Fact]
    public void AWizardSaveThatDoesNotLoadIsNotWritten()
    {
        File.WriteAllText(Path.Combine(folder, "custom-2026-12-01.yaml"), Custom("2026-12-02", 6));
        var (window, _) = Start();
        var view = new FakeWindow();
        window.Window = view;
        window.OpenPhilosophyWizardCommand.Execute(null);
        var wizard = view.Wizard!;
        (wizard.IsManufacturer, wizard.Name, wizard.Room) = (false, "Mine", true);
        wizard.Limit("room").Max = "4";
        (wizard.SignBy, wizard.SignDate) = ("Me", "2026-12-07");
        wizard.SaveCommand.Execute(null);
        Assert.False(File.Exists(Path.Combine(folder, "custom-2026-12-07.yaml")));
        Assert.Contains("custom-2026-12-01.yaml", wizard.Status, StringComparison.Ordinal);
    }

    // An old custom.yaml (#300) with values that map, and values that do not: the blank with these values set.
    private static readonly string OldCustom = OldWith(new()
    {
        ["proav"] = "1",
        ["count"] = "[chain, tiers, hubs]",
        ["link"] = "https://example.com/our-rules",
        ["limits.tiers.max"] = "7",
        ["limits.chain.recommended"] = "4",
        ["limits.chain.max"] = "5",
        ["limits.hubs.max"] = "4",
        ["limits.buses.usb2.hubs.max"] = "3",
        ["limits.camera_audio.tiers.max"] = "5",
        ["limits.exceeded_note"] = "Call IT",
        ["platforms.windows.limits.chain.max"] = "8",
        ["platforms.windows.chips.intel.mst"] = "1",
        ["platforms.windows.chips.intel.limits.chain.max"] = "6",
    }) + "notes:\n  - \"Made by me\"\n";

    // Sets keys of the old blank by their dotted path: each key line is found by its indentation.
    private static string OldWith(Dictionary<string, string> values)
    {
        var path = new List<string>();
        var lines = CustomGuide.Blank(DatabaseFormats.Read(4, EmbeddedDatabase.Files()[4])).Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var text = lines[i].Split('#')[0].TrimEnd();
            if (text.Trim().Length == 0 || !text.Contains(':', StringComparison.Ordinal))
            {
                continue;
            }
            var depth = (text.Length - text.TrimStart().Length) / 2;
            path.RemoveRange(Math.Min(depth, path.Count), path.Count - Math.Min(depth, path.Count));
            var key = text.Trim()[..text.Trim().IndexOf(':', StringComparison.Ordinal)];
            path.Add(key);
            if (values.TryGetValue(string.Join('.', path), out var value))
            {
                lines[i] = $"{new string(' ', depth * 2)}{key}: {value}";
            }
        }
        return string.Join('\n', lines);
    }

    private (MainViewModel Window, FakeWindow View, EventLog Log) StartWithView()
    {
        var (window, log) = Start();
        var view = new FakeWindow();
        window.Window = view;
        return (window, view, log);
    }

    // #432: "Edit..." on a dated Custom opens the wizard with its answers, as a new version dated today.
    [Fact]
    public void EditOpensTheWizardOnTheDatedCustomInUse()
    {
        File.WriteAllText(Path.Combine(folder, "custom-2026-12-01.yaml"), Custom("2026-12-01", 6));
        var (window, view, _) = StartWithView();
        window.Guides.Single(option => option.IsCustom).EditCommand!.Execute(null);
        var wizard = view.Wizard!;
        Assert.Equal(["tiers"], wizard.Counts);
        Assert.Equal("6", wizard.Limit("tiers").Max);
        Assert.Equal("Me", wizard.SignBy);
        Assert.Equal(DateTime.Today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), wizard.SignDate);

        // Saving writes a new dated version, which is then used; the older is kept.
        wizard.SignDate = "2026-12-09";
        wizard.Limit("tiers").Max = "5";
        wizard.SaveCommand.Execute(null);
        Assert.Equal("custom-2026-12-09.yaml", window.Guide!.File);
        Assert.Equal(["custom-2026-12-01.yaml"], window.Guide.OlderFiles);
    }

    // A kept draft is where the user left off: Edit opens it rather than the file.
    [Fact]
    public void EditOpensAKeptDraftFirst()
    {
        File.WriteAllText(Path.Combine(folder, "custom-2026-12-01.yaml"), Custom("2026-12-01", 6));
        var (window, view, _) = StartWithView();
        window.Guides.Single(option => option.IsCustom).EditCommand!.Execute(null);
        view.Wizard!.Limit("tiers").Max = "4";
        window.PhilosophyWizardClosed(view.Wizard, keepDraft: true);
        window.Guides.Single(option => option.IsCustom).EditCommand!.Execute(null);
        Assert.Equal("4", view.Wizard!.Limit("tiers").Max);
    }

    // #432: the offer comes once, with an old custom.yaml and no dated version; either answer keeps that it was shown.
    [Fact]
    public void TheConversionIsOfferedOnce()
    {
        File.WriteAllText(Path.Combine(folder, "custom.yaml"), OldCustom);
        var (window, view, log) = StartWithView();
        Assert.True(window.ShowsConversionOffer, string.Join(" | ", log.Entries.Select(entry => entry.Text)));
        window.NotNowCommand.Execute(null);
        Assert.False(window.ShowsConversionOffer);
        Assert.Null(view.Wizard);
        Assert.False(Start().Window.ShowsConversionOffer);
    }

    [Fact]
    public void NoOfferWithoutAnOldCustomOrWithADatedOne()
    {
        Assert.False(Start().Window.ShowsConversionOffer);
        File.WriteAllText(Path.Combine(folder, "custom.yaml"), OldCustom);
        File.WriteAllText(Path.Combine(folder, "custom-2026-12-01.yaml"), Custom("2026-12-01", 6));
        Assert.False(Start().Window.ShowsConversionOffer);
        Assert.False(Start(unlock: false).Window.ShowsConversionOffer);
    }

    // #432: Convert fills the wizard from the old file; what maps is marked "from your old Custom", what does not is a
    // note with the field left empty; the old file is never changed, and a saved conversion is used.
    [Fact]
    public void ConvertFillsTheWizardFromTheOldFileAndKeepsIt()
    {
        File.WriteAllText(Path.Combine(folder, "custom.yaml"), OldCustom);
        var (window, view, _) = StartWithView();
        window.ConvertCustomCommand.Execute(null);
        Assert.False(window.ShowsConversionOffer);
        var wizard = view.Wizard!;
        WizardQuestion Question(string key) => wizard.Questions.Single(question => question.Key == key);

        Assert.Equal(["chain", "tiers"], wizard.Counts);
        Assert.False(wizard.Room);
        Assert.True(wizard.ProAv);
        Assert.Equal(("4", "5"), (wizard.Limit("chain").Recommended, wizard.Limit("chain").Max));
        Assert.Equal("7", wizard.Limit("tiers").Max);
        Assert.Contains(wizard.SpecialCases, limit => limit is { Measure: "tiers", Devices: "camera, audio", Max: "5", On: "" });
        Assert.Contains(wizard.SpecialCases, limit => limit is { Measure: "chain", On: "windows", Max: "8" });
        Assert.Contains(wizard.SpecialCases, limit => limit is { Measure: "chain", On: "windows/intel", Max: "6" });
        Assert.Equal("Made by me", wizard.Notes);

        Assert.Equal(Strings.WizardFromOld, Question("counts").Origin);
        Assert.Equal(Strings.WizardFromOld, Question("limit:chain").Origin);
        Assert.Equal(Strings.WizardNewQuestion, Question("signoff").Origin);
        Assert.Equal(Strings.WizardNewQuestion, Question("hubs.use").Origin);

        // Not mapped: hubs (count, limit, per bus), mst, the exceeded note and the link, each as a note.
        Assert.Contains("'hubs'", Question("counts").Note, StringComparison.Ordinal);
        Assert.Contains("max 4", Question("counts").Note, StringComparison.Ordinal);
        Assert.Contains("usb2", Question("special").Note, StringComparison.Ordinal);
        Assert.Contains("windows/intel", Question("special").Note, StringComparison.Ordinal);
        Assert.Contains("Call IT", Question("notes").Note, StringComparison.Ordinal);
        // Review of #432: windows' chain max 8, and intel's 6 under it, replaced the global 5 there; now every level
        // applies and the strictest wins, so each is a note, compared with the strictest above it.
        var looser = Question("special").Note.Split('\n').Where(line => line.Contains("strictest", StringComparison.Ordinal)).ToList();
        Assert.Contains(looser, line => line.Contains("(windows)", StringComparison.Ordinal) && line.Contains('8'));
        Assert.Contains(looser, line => line.Contains("(windows/intel)", StringComparison.Ordinal) && line.Contains('6') && line.Contains('5'));
        // camera_audio tiers set only its max: the empty recommended used USB-Helper's value.
        Assert.Contains(Question("special").Note.Split('\n'), line => line.Contains("camera and audio limit for tiers", StringComparison.Ordinal));
        // Each empty half fell back to USB-Helper's value, and so did the camera and audio limit for chain.
        Assert.Contains("recommended", Question("limit:tiers").Note, StringComparison.Ordinal);
        Assert.Contains(Question("special").Note.Split('\n'), line => line.Contains("no camera and audio limit for chain", StringComparison.Ordinal));
        Assert.DoesNotContain("recommended , ", Question("counts").Note, StringComparison.Ordinal);
        Assert.Contains("https://example.com/our-rules", Question("source").Note, StringComparison.Ordinal);
        Assert.Empty(wizard.Sources);
        wizard.GoTo("counts");
        Assert.True(wizard.HasCurrentNote);

        (wizard.SignBy, wizard.SignDate) = ("Me", "2026-12-10");
        wizard.SaveCommand.Execute(null);
        Assert.Equal("custom-2026-12-10.yaml", window.Guide!.File, StringComparer.Ordinal);
        Assert.Equal(OldCustom, File.ReadAllText(Path.Combine(folder, "custom.yaml")));
        Assert.False(Start().Window.ShowsConversionOffer);
    }

    // Review of #432: a converted wizard closed with its draft kept still shows the marks and notes when it opens again.
    [Fact]
    public void AKeptConversionDraftKeepsItsNotes()
    {
        File.WriteAllText(Path.Combine(folder, "custom.yaml"), OldCustom);
        var (window, view, _) = StartWithView();
        window.ConvertCustomCommand.Execute(null);
        window.PhilosophyWizardClosed(view.Wizard!, keepDraft: true);
        window.Guides.Single(option => option.IsCustom).EditCommand!.Execute(null);
        var again = view.Wizard!.Questions.Single(question => question.Key == "counts");
        Assert.Contains("'hubs'", again.Note, StringComparison.Ordinal);
        Assert.Equal(Strings.WizardFromOld, again.Origin);
    }

    // Review of #432: locking hides the offer, and unlocking shows it again while it was not answered.
    [Fact]
    public void LockingHidesTheOffer()
    {
        File.WriteAllText(Path.Combine(folder, "custom.yaml"), OldCustom);
        var log = new EventLog();
        var settings = SettingsViewModel.Load(new SettingsFile(Path.Combine(folder, "settings.json")), log);
        var entitlements = new CodeEntitlements(TestKeys, settings, log);
        Assert.Equal(UnlockResult.Unlocked, entitlements.Unlock(TestEmail, TestCode));
        var window = new MainViewModel(DatabaseFormats.Read(4, EmbeddedDatabase.Files()[4]), [], new ComputerIdentity("", "", Platform: "windows-intel"),
            log: log, settings: settings, entitlements: entitlements);
        Assert.True(window.ShowsConversionOffer);
        entitlements.Remove();
        Assert.False(window.ShowsConversionOffer);
        window.ConvertCustomCommand.Execute(null);
        Assert.False(settings.CustomConversionOffered);
        Assert.Equal(UnlockResult.Unlocked, entitlements.Unlock(TestEmail, TestCode));
        Assert.True(window.ShowsConversionOffer);
    }

    // #376: Settings → Test a philosophy file... reads a file as the database does: what it is, or each problem's line.
    [Fact]
    public void TestingAPhilosophyFileSaysWhatItIsOrWhatIsWrong()
    {
        var (window, log) = Start();
        var loads = window.TestPhilosophyFile("mine-2026-12-01.yaml", Custom("2026-12-01", 6));
        Assert.Contains("mine-2026-12-01.yaml loads", loads, StringComparison.Ordinal);
        Assert.Contains("2026-12-01", loads, StringComparison.Ordinal);

        var wrong = window.TestPhilosophyFile("mine-2026-12-01.yaml", Custom("2026-12-01", 6) + "\nmst: 1\n");
        Assert.Contains("mine-2026-12-01.yaml:", wrong, StringComparison.Ordinal);
        Assert.Contains("mst", wrong, StringComparison.Ordinal);
        Assert.Contains(log.Entries, entry => entry.Text == "Philosophy file tested: mine-2026-12-01.yaml has 1 problem(s)");

        // Review of #376: a name that is not <id>-<date>.yaml says how to name it, and never throws.
        foreach (var name in new[] { "mine-2026-12-01.yml", "a.y", "MINE-2026-12-01.YAML", ".yaml" })
        {
            Assert.Contains("<id>-<YYYY-MM-DD>.yaml", window.TestPhilosophyFile(name, Custom("2026-12-01", 6)), StringComparison.Ordinal);
        }
    }
}
