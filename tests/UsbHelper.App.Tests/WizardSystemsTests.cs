using UsbHelper.App.ViewModels;
using UsbHelper.Core.Database;

namespace UsbHelper.App.Tests;

// The wizard's operating systems as tick boxes: every system and chip is ticked (covers all); unticking leaves it out.
public class WizardSystemsTests
{
    private static readonly HardwareDatabase Database = DatabaseFormats.Read(4, EmbeddedDatabase.Files()[4]);

    private static WizardChip Chip(PhilosophyWizardViewModel wizard, string platform, string chip) =>
        wizard.Systems.Single(system => system.Platform == platform).Chips.Single(each => each.Chip == chip);

    [Fact]
    public void EverySystemIsTickedAndCoversAllAtFirst()
    {
        var wizard = new PhilosophyWizardViewModel(Database);

        Assert.NotEmpty(wizard.Systems);
        Assert.All(wizard.Systems.SelectMany(system => system.Chips), chip => Assert.True(chip.IsChecked));
        Assert.Equal("", wizard.OperatingSystems);
    }

    [Fact]
    public void UntickingASystemOrAChipLeavesItOut()
    {
        var wizard = new PhilosophyWizardViewModel(Database);
        var keep = Database.Platforms.Values.Select(profile => profile.Platform).Distinct().Where(platform => platform is "windows" or "macos").ToList();

        foreach (var system in wizard.Systems.Where(system => !keep.Contains(system.Platform)))
        {
            system.ToggleAll.Execute(null);
        }

        Assert.Equal("windows, macos", wizard.OperatingSystems);

        var linux = wizard.Systems.Single(system => system.Platform is "linux" or "android"); // Android until #554 is on the database branch.
        var chip = linux.Chips[0];
        chip.IsChecked = true;

        Assert.Equal($"windows, macos, {linux.Platform}/{chip.Chip}", wizard.OperatingSystems);
    }

    [Fact]
    public void TypedOrLoadedSystemsTickTheBoxes()
    {
        var wizard = new PhilosophyWizardViewModel(Database) { OperatingSystems = "macos, windows/intel" };

        Assert.True(wizard.Systems.Single(system => system.Platform == "macos").Chips.All(chip => chip.IsChecked));
        Assert.True(Chip(wizard, "windows", "intel").IsChecked);
        Assert.False(Chip(wizard, "windows", "amd").IsChecked);
        Assert.DoesNotContain(wizard.Systems.Single(system => system.Platform is "linux" or "debian").Chips, chip => chip.IsChecked);
    }
}
