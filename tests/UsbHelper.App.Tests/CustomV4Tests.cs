using UsbHelper.App.Licensing;
using UsbHelper.App.Settings;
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

    private (MainViewModel Window, EventLog Log) Start()
    {
        var log = new EventLog();
        var settings = SettingsViewModel.Load(new SettingsFile(Path.Combine(folder, "settings.json")), log);
        var entitlements = new CodeEntitlements(TestKeys, settings, log);
        Assert.Equal(UnlockResult.Unlocked, entitlements.Unlock(TestEmail, TestCode));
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
}
