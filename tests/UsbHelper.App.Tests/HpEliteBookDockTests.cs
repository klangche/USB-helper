using UsbHelper.App.Resources;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.Export;

namespace UsbHelper.App.Tests;

/// <summary>
/// The owner's HP EliteBook 840 G8 with the USB4 dock (#399), from its setup.json: the dock's hubs are outside the
/// computer and the camera, fingerprint reader and Bluetooth are built in, so its computer hubs are measured, 0.
/// </summary>
public class HpEliteBookDockTests
{
    // USB Standard as these tests need it (#399), in place of every version in the database: the tiers rule, optionally
    // for Windows only, and what an unknown computer hub is.
    private static string UsbStandard(string unknown, string on = "") => $$"""
        name: USB Standard
        selectable: true
        proav: 0
        measures:
          tiers:
            counts: [root_hub, computer_hub, hub, marked_hub, cable_length, device]
            computer_hub: { from: [detected, computer, chip], unknown: {{unknown}} }
        rules:
          - { measure: tiers, {{on}}max: 7 }
        """;

    private static MainViewModel Load(string guide, string? text = null)
    {
        var setup = SetupFile.FromJson(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Setup", "hp-elitebook-840-g8-usb4-dock", "setup.json")));
        var files = new Dictionary<string, string>(EmbeddedDatabase.Files()[4]);
        if (text != null)
        {
            // The test's text replaces every version of the guide.
            TestGuides.Replace(files, "crestron", text);
        }
        var window = new MainViewModel(Core.Database.DatabaseFormats.Read(4, files), [], setup.Computer, () => setup.Displays);
        window.IncludeThisComputer = true; // Off at every start.
        window.Load(setup.Controllers);
        window.Guides.Single(option => option.Guide?.Id == guide).IsSelected = true;
        foreach (var option in window.OperatingSystems.Concat(window.Computers))
        {
            option.IsChecked = setup.CheckedProfiles.Contains(option.Profile.Id);
        }
        return window;
    }

    // Linux once the database has it (#516); Ubuntu and Debian before. Drop the fallback when #554 is on the database branch.
    private static readonly string Linux = EmbeddedDatabase.Files()[4].ContainsKey("platforms/linux.yaml") ? "linux" : "ubuntu";
    private static readonly string OtherLinux = Linux == "linux" ? "linux" : "debian";

    // Bugs 1 and 2: this computer is judged with what it measures; Linux ARM's computer hubs are unknown in the
    // database, so that ticked system never borrows this computer's measurement. With "detected" it is grey and not
    // judged (#468); with "open" (at least) it is judged as a minimum, here not fully known (#574).
    [Theory]
    [InlineData("open", "notFullyKnown")]
    [InlineData("detected", "notDefined")]
    public void TheMeasuredComputerIsGreenAndATickedSystemWithoutAValueNeverBorrowsTheMeasurement(string unknown, string expected)
    {
        var window = Load("crestron", UsbStandard(unknown));
        foreach (var option in window.OperatingSystems.Concat(window.Computers))
        {
            option.IsChecked = option.Profile.Id == Linux + "-arm";
        }

        Assert.Equal(StatusColors.Word(Core.Diagnostics.StatusLabel.WithinLimits), window.ThisComputerRow!.Word);
        Assert.Equal(StatusColors.Word(Core.Diagnostics.StatusLabel.NotEnoughEvidence), window.StatusRows.Single().Word);
        Assert.Contains(expected == "notDefined" ? Strings.StatusNotDefined : Strings.StatusNotFullyKnown, window.OverallText, StringComparison.Ordinal);
    }

    // The overall line names why the grey systems are grey: one the guide does not define (#468), one whose count is open
    // although the guide has a limit (#399), or one without a limit.
    [Theory]
    [InlineData(new[] { "linux-arm", "macos-apple-silicon" }, "detected", "notDefined")]
    [InlineData(new[] { "windows-amd" }, "1", "notFullyKnown")]
    [InlineData(new[] { "macos-apple-silicon" }, "open", "grey")]
    public void TheOverallLineLooksOnlyAtTheGreySystems(string[] ticked, string unknown, string expected)
    {
        ticked = [.. ticked.Select(id => id.Replace("linux-", Linux + "-", StringComparison.Ordinal))];
        // USB4 routers are not measured on Windows (#267), so a routers rule leaves the count open where it applies.
        var guide = UsbStandard(unknown, on: $"on: [windows, {Linux}], ").Replace("measures:\n", "measures:\n  routers: { counts: [usb4_router] }\n", StringComparison.Ordinal)
            + "\n  - { measure: routers, on: [windows], max: 5 }\n";
        var window = Load("crestron", guide);
        window.IncludeThisComputer = false; // The ticked systems alone: a measured computer is in the verdict too.
        foreach (var option in window.OperatingSystems.Concat(window.Computers))
        {
            option.IsChecked = ticked.Contains(option.Profile.Id);
        }

        Assert.All(window.StatusRows, row => Assert.Equal(StatusColors.Word(Core.Diagnostics.StatusLabel.NotEnoughEvidence), row.Word));
        Assert.Contains(expected switch { "notDefined" => Strings.StatusNotDefined, "notFullyKnown" => Strings.StatusNotFullyKnown, _ => Strings.StatusNotEnoughEvidence },
            window.OverallText, StringComparison.Ordinal);
    }

    // #468: the findings panel lists the strictest system the philosophy defines, never one it does not (Linux here).
    [Fact]
    public void TheFindingsComeFromASystemThePhilosophyDefines()
    {
        var window = Load("crestron", UsbStandard("1").Replace("proav: 0", "proav: 0\noperating systems: windows", StringComparison.Ordinal)
            .Replace("max: 7", "max: 2", StringComparison.Ordinal));
        foreach (var option in window.OperatingSystems.Concat(window.Computers))
        {
            option.IsChecked = option.Profile.Id is "windows-intel" || option.Profile.Platform == OtherLinux;
        }

        Assert.Contains(window.Findings, finding => finding.Message.Contains(", limit 2", StringComparison.Ordinal));
    }

    // With nothing ticked the grey line keeps its first meaning.
    [Fact]
    public void WithNothingTickedTheOverallLineSaysSo()
    {
        var window = Load("usb-helper");
        window.IncludeThisComputer = false;
        foreach (var option in window.OperatingSystems.Concat(window.Computers))
        {
            option.IsChecked = false;
        }

        Assert.Contains(Strings.StatusNotEnoughEvidence, window.OverallText, StringComparison.Ordinal);
    }

    // With nothing ticked but this computer measured, its own platform and chip still judge the tree.
    [Fact]
    public void WithNothingTickedTheMeasuredComputerStillJudges()
    {
        var window = Load("usb-helper");
        foreach (var option in window.OperatingSystems.Concat(window.Computers))
        {
            option.IsChecked = false;
        }

        Assert.NotNull(window.ThisComputerRow);
        Assert.DoesNotContain(Strings.StatusNotEnoughEvidence, window.OverallText, StringComparison.Ordinal);
    }
}
