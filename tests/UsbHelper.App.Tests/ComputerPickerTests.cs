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
    public void SearchIsOneFlatListOfEveryMachineThatMatchesAnyTerm()
    {
        var picker = Picker();

        picker.Search = "apple";
        var apple = picker.Found.Count;
        picker.Search = "apple windows";

        Assert.True(apple > 0);
        Assert.True(picker.Found.Count > apple);
        Assert.True(picker.IsSearching);
        picker.Search = "zzzz-nothing";
        Assert.True(picker.NothingFound);
        picker.Search = "";
        Assert.True(picker.IsBrowsing);
        Assert.Empty(picker.Found);
    }

    [Fact]
    public void DatabaseValuesAreAllInGeneric()
    {
        var generic = Picker().Groups.Single(group => group.Name == "Generic");

        Assert.All(generic.All, option => Assert.NotNull(option.Laptop));
        Assert.Contains(generic.All, option => option.Label.Contains("MacBook, Apple silicon"));
    }

    [Fact]
    public void MenuNamesAreShortAndTheHoverHasTheRest()
    {
        var option = Picker().Groups.SelectMany(group => group.All).First(each => each.Laptop != null && each.Label.Contains(" ("));

        Assert.DoesNotContain("(", option.MenuLabel);
        Assert.Contains(option.Label, option.MenuTip);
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
    public void TickFoundTicksOnlyTheMatches()
    {
        var picker = Picker();
        picker.Search = "M4";

        picker.TickFound.Execute(null);

        Assert.Equal(picker.Found.Count, picker.Selected.Count);
        Assert.All(picker.Selected, option => Assert.Contains("M4", option.Label));
    }
}

public class MacListTests
{
    [Fact]
    public void EachMeasuredMacIsListedOnceWithItsRealSize()
    {
        var database = UsbHelper.Core.Database.DatabaseFormats.Read(UsbHelper.Core.Database.DatabaseFormats.Newest,
            UsbHelper.App.EmbeddedDatabase.Files()[UsbHelper.Core.Database.DatabaseFormats.Newest]);
        var labels = new MainViewModel(database, [], new UsbHelper.Core.Detection.ComputerIdentity("Dell Inc.", "Latitude 7450"))
            .Computers.Select(option => option.Label).ToList();

        Assert.Single(labels, label => label.Contains("MacBookPro18,2"));
        Assert.Contains("MacBook Pro 16-inch, M1 Max (MacBookPro18,2, measured)", labels);
        Assert.Contains("MacBook Air 15-inch, M4 (Mac16,13, measured)", labels);
    }
}
