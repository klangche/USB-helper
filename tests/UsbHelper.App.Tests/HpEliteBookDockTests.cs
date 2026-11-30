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
    // USB Standard as these tests need it (#399), in place of the database's newest version under whatever name it has,
    // dated (#389) or not: the tiers rule, optionally for Windows only, and what an unknown computer hub is.
    private static string UsbStandard(string unknown, string on = "") => $$"""
        name: USB Standard
        selectable: true
        proav: 0
        {{SignedOff}}
        measures:
          tiers:
            counts: [root_hub, computer_hub, hub, marked_hub, cable_length, device]
            computer_hub: { from: [detected, computer, chip], unknown: {{unknown}} }
        rules:
          - { measure: tiers, {{on}}max: 7 }
        """;

    // The sign-off a dated file needs, filled in by Load with the file's own date; empty for an undated file.
    private const string SignedOff = "SIGNED_OFF";

    private static MainViewModel Load(string guide, string? desktop = null)
    {
        var setup = SetupFile.FromJson(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Setup", "hp-elitebook-840-g8-usb4-dock", "setup.json")));
        var files = new Dictionary<string, string>(EmbeddedDatabase.Files()[4]);
        if (desktop != null)
        {
            // The newest version is the one used (#389): an undated name sorts before any dated one.
            var file = files.Keys.Where(name => name == "guides/desktop.yaml" || name.StartsWith("guides/desktop-", StringComparison.Ordinal))
                .Max(StringComparer.Ordinal)!;
            var date = file.Length > "guides/desktop.yaml".Length ? file["guides/desktop-".Length..^".yaml".Length] : null;
            files[file] = desktop.Replace(SignedOff, date == null ? "" : $"signed off: {{ by: Test, date: {date} }}", StringComparison.Ordinal);
        }
        var window = new MainViewModel(Core.Database.DatabaseFormats.Read(4, files), [], setup.Computer, () => setup.Displays);
        window.Load(setup.Controllers);
        window.Guides.Single(option => option.Guide?.Id == guide).IsSelected = true;
        foreach (var option in window.OperatingSystems.Concat(window.Computers))
        {
            option.IsChecked = setup.CheckedProfiles.Contains(option.Profile.Id);
        }
        return window;
    }

    // Bugs 1 and 2: this computer is judged with what it measures; windows-intel's computer hubs are unknown in the database.
    [Fact]
    public void TheMeasuredComputerIsGreenAndTheOverallLineSaysWhyTheTickedSystemIsNotKnown()
    {
        var window = Load("usb-helper");

        Assert.Equal(StatusColors.Word(Core.Diagnostics.ConnectionStatus.Green), window.ThisComputerRow!.Word);
        Assert.Equal(StatusColors.Word(Core.Diagnostics.ConnectionStatus.Grey), window.StatusRows.Single().Word);
        Assert.DoesNotContain("no profile", window.OverallText, StringComparison.Ordinal);
        Assert.Contains(Strings.StatusNotFullyKnown, window.OverallText, StringComparison.Ordinal);
    }

    // Bug 3: USB Standard judges a ticked system with unknown computer hubs on what this computer measures. The database
    // change is a separate pull request on the database branch, so this test gives the built-in copy its own USB Standard.
    [Fact]
    public void UsbStandardJudgesTheTickedSystemOnWhatIsMeasured()
    {
        var window = Load("desktop", UsbStandard("detected"));

        Assert.Equal(StatusColors.Word(Core.Diagnostics.ConnectionStatus.Green), window.ThisComputerRow!.Word);
        Assert.Equal(StatusColors.Word(Core.Diagnostics.ConnectionStatus.Green), window.StatusRows.Single().Word);
        Assert.Equal(string.Format(System.Globalization.CultureInfo.CurrentCulture, Strings.Overall, Strings.StatusGreen), window.OverallText);
    }

    // Two grey systems, one with a limit and one without: a count is incomplete, so "not fully known"; the one without a
    // limit alone keeps "no limit to judge by" (#399).
    [Theory]
    [InlineData(new[] { "windows-intel", "macos-apple-silicon" }, true)]
    [InlineData(new[] { "macos-apple-silicon" }, false)]
    public void TheOverallLineLooksOnlyAtTheGreySystems(string[] ticked, bool notFullyKnown)
    {
        var window = Load("desktop", UsbStandard("open", on: "on: [windows], "));
        foreach (var option in window.OperatingSystems.Concat(window.Computers))
        {
            option.IsChecked = ticked.Contains(option.Profile.Id);
        }

        Assert.All(window.StatusRows, row => Assert.Equal(StatusColors.Word(Core.Diagnostics.ConnectionStatus.Grey), row.Word));
        Assert.Contains(notFullyKnown ? Strings.StatusNotFullyKnown : Strings.StatusGrey, window.OverallText, StringComparison.Ordinal);
    }

    // With nothing ticked the grey line keeps its first meaning.
    [Fact]
    public void WithNothingTickedTheOverallLineSaysSo()
    {
        var window = Load("usb-helper");
        foreach (var option in window.OperatingSystems.Concat(window.Computers))
        {
            option.IsChecked = false;
        }

        Assert.Contains(Strings.StatusGrey, window.OverallText, StringComparison.Ordinal);
    }
}
