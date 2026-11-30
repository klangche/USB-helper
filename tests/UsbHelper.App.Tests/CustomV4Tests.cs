using UsbHelper.App.Licensing;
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
        window.Guides.Single(option => option.IsCustom).WizardCommand!.Execute(null);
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
}
