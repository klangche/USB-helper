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
    private static MainViewModel Load(string guide, Func<string, string>? desktop = null)
    {
        var setup = SetupFile.FromJson(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Setup", "hp-elitebook-840-g8-usb4-dock", "setup.json")));
        var files = new Dictionary<string, string>(EmbeddedDatabase.Files()[4]);
        if (desktop != null)
        {
            files["guides/desktop.yaml"] = desktop(files["guides/desktop.yaml"]);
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
    // change is a separate pull request on the database branch, so this test makes it on the built-in copy.
    [Fact]
    public void UsbStandardJudgesTheTickedSystemOnWhatIsMeasured()
    {
        var window = Load("desktop", yaml => yaml.Replace("unknown: open", "unknown: detected", StringComparison.Ordinal));

        Assert.Equal(StatusColors.Word(Core.Diagnostics.ConnectionStatus.Green), window.ThisComputerRow!.Word);
        Assert.Equal(StatusColors.Word(Core.Diagnostics.ConnectionStatus.Green), window.StatusRows.Single().Word);
        Assert.Equal(string.Format(System.Globalization.CultureInfo.CurrentCulture, Strings.Overall, Strings.StatusGreen), window.OverallText);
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
