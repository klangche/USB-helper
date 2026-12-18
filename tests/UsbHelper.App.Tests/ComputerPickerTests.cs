using UsbHelper.App.ViewModels;
using UsbHelper.Core.Detection;

namespace UsbHelper.App.Tests;

public class ComputerPickerTests
{
    private static ComputerPicker Picker()
    {
        var database = UsbHelper.Core.Database.DatabaseFormats.Read(UsbHelper.Core.Database.DatabaseFormats.Newest,
            UsbHelper.App.EmbeddedDatabase.Files()[UsbHelper.Core.Database.DatabaseFormats.Newest]);
        return new MainViewModel(database, [], new ComputerIdentity("Dell Inc.", "Latitude 7450")).ComputerList;
    }

    [Fact]
    public void TermsAreSplitAtSpacesAndKeepQuotedPhrasesAndDropAnd()
    {
        Assert.Equal(["ASUS", "Apple", "M1", "AMD"], ComputerPicker.Terms("ASUS AND Apple, M1 + AMD"));
        Assert.Equal(["xps 13", "dell"], ComputerPicker.Terms("\"xps 13\" OR dell"));
        Assert.Empty(ComputerPicker.Terms("   "));
    }

    [Fact]
    public void EveryComputerIsInOneBrandGroupWhateverTheSpellingOfTheBrand()
    {
        var picker = Picker();

        Assert.NotEmpty(picker.Groups);
        Assert.Equal(picker.Groups.Select(group => group.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count(), picker.Groups.Count);
        Assert.Contains(picker.Groups, group => group.Name == "Apple");
        Assert.DoesNotContain(picker.Groups, group => group.Name is "MacBook" or "ASUSTeK");
    }

    [Fact]
    public void SearchShowsEveryComputerThatMatchesAnyTerm()
    {
        var picker = Picker();
        var total = picker.Groups.Sum(group => group.All.Count);

        picker.Search = "apple";
        var apple = picker.Groups.SelectMany(group => group.Sections).SelectMany(section => section.Items).ToList();
        picker.Search = "apple windows";
        var both = picker.Groups.SelectMany(group => group.Sections).SelectMany(section => section.Items).ToList();

        Assert.NotEmpty(apple);
        Assert.True(both.Count > apple.Count);
        Assert.All(picker.Groups, group => Assert.True(group.IsExpanded));
        picker.Search = "zzzz-nothing";
        Assert.True(picker.NothingFound);
        picker.Search = "";
        Assert.Equal(total, picker.Groups.Sum(group => group.All.Count));
    }

    [Fact]
    public void TheBrandBoxTicksWhatIsShownAndTheSelectionListsIt()
    {
        var picker = Picker();
        var group = picker.Groups.First(each => each.Name == "Apple");

        group.ToggleAll.Execute(null);

        Assert.True(group.State);
        Assert.Equal(group.All.Count, picker.Selected.Count);
        picker.ClearAll.Execute(null);
        Assert.False(group.State);
        Assert.False(picker.HasSelected);
    }

    [Fact]
    public void WhileSearchingTheBrandBoxTicksOnlyTheMatches()
    {
        var picker = Picker();
        picker.Search = "M4";
        var group = picker.Groups.Single(each => each.Name == "Apple");

        group.ToggleAll.Execute(null);

        Assert.All(picker.Selected, option => Assert.Contains("M4", option.Label));
        Assert.True(picker.Selected.Count < group.All.Count);
    }
}
