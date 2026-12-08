using UsbHelper.App.ViewModels;

namespace UsbHelper.App.Tests;

/// <summary>
/// The philosophy wizard's window (#402, #387): the questions by section, Previous and Next, jumping by click, flags,
/// progress over the required questions only, and the draft kept on closing. #403 adds the last sections.
/// </summary>
public class PhilosophyWizardTests
{
    private static string[] Keys(PhilosophyWizardViewModel wizard) => [.. wizard.Questions.Select(question => question.Key)];

    private static WizardQuestion Question(PhilosophyWizardViewModel wizard, string key) => wizard.Questions.Single(question => question.Key == key);

    [Fact]
    public void TheQuestionsFollowTheAnswers()
    {
        var wizard = new PhilosophyWizardViewModel();
        string[] first = ["type", "name", "source", "basis", "counts"];
        string[] last = ["special", "cables", "notes", "signoff", "review"];
        Assert.Equal([.. first, .. last], Keys(wizard));

        wizard.Room = true;
        Assert.Equal([.. first, "limit:room", .. last], Keys(wizard));
        Assert.Equal("4.1", Question(wizard, "limit:room").Number);

        // Chain adds the computer's own hubs, so section 5 appears.
        wizard.Chain = true;
        Assert.Equal([.. first, "limit:chain", "limit:room", "hubs.unknown", .. last], Keys(wizard));
        Assert.Equal("5.1", Question(wizard, "hubs.unknown").Number);

        // Tiers converts a cable's length: active cables are asked too.
        wizard.Tiers = true;
        Assert.Equal("5.2", Question(wizard, "cables.length").Number);
    }

    [Fact]
    public void NextAndPreviousKeepTheAnswers()
    {
        var wizard = new PhilosophyWizardViewModel();
        wizard.IsManufacturer = false;
        wizard.NextCommand.Execute(null);
        wizard.Name = "Mine";
        for (var i = 0; i < 3; i++)
        {
            wizard.NextCommand.Execute(null);
        }
        Assert.Equal("counts", wizard.Current!.Key);
        wizard.Tiers = true;
        wizard.NextCommand.Execute(null);
        wizard.CurrentLimit!.Recommended = "5";
        wizard.CurrentLimit.Max = "7";

        for (var i = 0; i < 6; i++)
        {
            wizard.PreviousCommand.Execute(null);
        }
        Assert.Equal("type", wizard.Current!.Key);
        Assert.True(wizard.IsCustomType);
        Assert.Equal("Mine", wizard.Name);
        Assert.True(wizard.Tiers);
        Assert.Equal("5", wizard.Limit("tiers").Recommended);
        Assert.Equal("7", wizard.Limit("tiers").Max);

        // Unticking and ticking a count again keeps its limits.
        wizard.Tiers = false;
        wizard.Tiers = true;
        Assert.Equal("5", wizard.Limit("tiers").Recommended);
    }

    [Fact]
    public void ClickingAQuestionJumpsThere()
    {
        var wizard = new PhilosophyWizardViewModel { Room = true };
        wizard.Current = Question(wizard, "limit:room");
        Assert.True(wizard.ShowsLimit);
        Assert.Same(wizard.Limit("room"), wizard.CurrentLimit);
        Assert.Equal("●", Question(wizard, "limit:room").Mark);
        Assert.False(Question(wizard, "type").IsCurrent);
        Assert.Contains("4", wizard.Heading, StringComparison.Ordinal);
    }

    [Fact]
    public void FlagsAreVisitedInOrderAndWrapAround()
    {
        var wizard = new PhilosophyWizardViewModel { Room = true, Chain = true };
        foreach (var key in new[] { "hubs.unknown", "source", "limit:room" })
        {
            wizard.Current = Question(wizard, key);
            wizard.FlagCommand.Execute(null);
        }
        wizard.Current = Question(wizard, "type");
        Assert.Equal("⚑", Question(wizard, "source").Mark);

        var visited = new List<string>();
        for (var i = 0; i < 4; i++)
        {
            wizard.NextFlagCommand.Execute(null);
            visited.Add(wizard.Current!.Key);
        }
        Assert.Equal(["source", "limit:room", "hubs.unknown", "source"], visited);

        wizard.PreviousFlagCommand.Execute(null);
        Assert.Equal("hubs.unknown", wizard.Current!.Key);

        // Flag again removes it.
        wizard.FlagCommand.Execute(null);
        Assert.False(Question(wizard, "hubs.unknown").IsFlagged);
    }

    [Fact]
    public void ProgressCountsTheRequiredQuestionsOnly()
    {
        var wizard = new PhilosophyWizardViewModel();

        // A custom philosophy: the source, the words it is built on, special cases, cables and notes are optional, so
        // type, name, counts, the limit and the sign-off are the required five.
        wizard.IsManufacturer = false;
        Assert.False(Question(wizard, "source").IsRequired);
        Assert.False(Question(wizard, "basis").IsRequired);
        Assert.False(Question(wizard, "notes").IsRequired);
        Assert.Equal(25, wizard.Progress);
        wizard.Room = true;
        Assert.Equal(40, wizard.Progress);
        wizard.Limit("room").Max = "4";
        wizard.Name = "Mine";
        Assert.Equal(80, wizard.Progress);
        wizard.SignBy = "Me";
        Assert.Equal(100, wizard.Progress);
        Assert.True(wizard.IsComplete);
        Assert.Contains("100", wizard.ProgressText, StringComparison.Ordinal);
    }

    [Fact]
    public void AManufacturerNeedsASourceAndQuotedLimits()
    {
        var wizard = new PhilosophyWizardViewModel { IsManufacturer = true, Room = true };
        Assert.True(Question(wizard, "source").IsRequired);
        Assert.False(Question(wizard, "source").IsAnswered);
        Assert.Equal("!", Question(wizard, "source").Mark);

        // A source with neither link nor PDF does not count.
        wizard.AddSourceCommand.Execute(null);
        Assert.False(Question(wizard, "source").IsAnswered);
        wizard.Sources[0].Link = "https://example.com/usb.pdf";
        Assert.True(Question(wizard, "source").IsAnswered);
        Assert.Equal("✓", Question(wizard, "source").Mark);

        // Numbers alone are not enough for a manufacturer: a quote and its source too.
        wizard.Limit("room").Max = "4";
        Assert.False(Question(wizard, "limit:room").IsAnswered);
        wizard.Limit("room").Quote = "Up to four hubs.";
        wizard.Limit("room").Source = "source1";
        Assert.True(Question(wizard, "limit:room").IsAnswered);

        // A manufacturer also needs the words it is built on, a name with a short name for the file, and a sign-off.
        Assert.True(Question(wizard, "basis").IsRequired);
        (wizard.BasisSource, wizard.BasisQuote) = ("source1", "Up to four hubs.");
        wizard.Name = "Acme";
        Assert.False(Question(wizard, "name").IsAnswered);
        wizard.Id = "acme";
        wizard.SignBy = "Ann";
        Assert.True(wizard.IsComplete);
    }

    [Theory]
    [InlineData("", "", false)]
    [InlineData("5", "", true)]
    [InlineData("", "7", true)]
    [InlineData("five", "7", false)]
    [InlineData("5.5", "", false)]
    public void ALimitNeedsWholeNumbers(string recommended, string max, bool answered)
    {
        var limit = new WizardLimit("room") { Recommended = recommended, Max = max };
        Assert.Equal(answered, limit.HasNumbers);
    }

    [Fact]
    public void TheDraftKeepsEveryAnswerTheFlagsAndTheCurrentQuestion()
    {
        var wizard = new PhilosophyWizardViewModel { IsManufacturer = true, Chain = true };
        wizard.AddSourceCommand.Execute(null);
        (wizard.Sources[0].Title, wizard.Sources[0].Pdf, wizard.Sources[0].Version, wizard.Sources[0].Author) = ("Guide", "guide.pdf", "2", "ACME");
        (wizard.Limit("chain").Recommended, wizard.Limit("chain").Quote, wizard.Limit("chain").Source) = ("3", "Three.", "source1");
        (wizard.UseChip, wizard.IfUnknown) = (false, "2");
        wizard.Current = Question(wizard, "counts");
        wizard.FlagCommand.Execute(null);
        wizard.Current = Question(wizard, "hubs.unknown");

        var again = PhilosophyWizardViewModel.FromDraft(wizard.DraftJson());
        Assert.Equal(wizard.DraftJson(), again.DraftJson());
        Assert.Equal("hubs.unknown", again.Current!.Key);
        Assert.True(Question(again, "counts").IsFlagged);
        Assert.Equal("guide.pdf", again.Sources[0].Pdf);
        Assert.Equal("Three.", again.Limit("chain").Quote);
        Assert.False(again.UseChip);
        Assert.Equal("2", again.IfUnknown);
        Assert.Equal(wizard.Progress, again.Progress);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("""{"Limits":[{}]}""")]
    [InlineData("""{"Limits":[null],"Sources":[null],"Flags":[null]}""")]
    public void ADraftThatCannotBeReadOpensAnEmptyWizard(string? json)
    {
        var wizard = PhilosophyWizardViewModel.FromDraft(json);
        Assert.Null(wizard.IsManufacturer);
        Assert.Equal("type", wizard.Current!.Key);
    }

    // Emptying the number to type a new one keeps "assume this many hubs" picked, so its box stays (#457).
    [Fact]
    public void AssumingHubsStaysPickedWhileTheNumberIsRetyped()
    {
        var wizard = new PhilosophyWizardViewModel { IfUnknownAssume = true };
        Assert.Equal("1", wizard.IfUnknown);

        wizard.IfUnknown = "";
        Assert.True(wizard.IfUnknownAssume);

        wizard.IfUnknownMeasured = true;
        Assert.False(wizard.IfUnknownAssume);
        Assert.Equal("measured", wizard.IfUnknown);
    }

    // − and + step by one, from empty + starts at the minimum, and a value outside the bounds steps towards them (#457).
    [Theory]
    [InlineData("3", 1, "4")]
    [InlineData("3", -1, "2")]
    [InlineData("1", -1, "1")]
    [InlineData("20", 1, "20")]
    [InlineData("", 1, "1")]
    [InlineData("", -1, "")]
    [InlineData("none", -1, "none")]
    [InlineData("150", -1, "149")]
    public void TheStepperStepsByOne(string text, int by, string expected)
    {
        AvaloniaUiThread.Run(() =>
        {
            var stepper = new NumberStepper { Minimum = 1, Text = text };
            stepper.Step(by);
            Assert.Equal(expected, stepper.Text);
        });
    }

    // A limit the slider cannot show stays as it is; only a move writes, and the start writes "not stated" (#457 review).
    [Theory]
    [InlineData("15", 15d)]
    [InlineData("25", 20d)]
    [InlineData("none", 0d)]
    [InlineData("", 0d)]
    public void TheSliderNeverRewritesALimit(string text, double shown)
    {
        AvaloniaUiThread.Run(() =>
        {
            var slider = new LimitSlider { Maximum = 20, Text = text };
            Assert.Equal(shown, slider.Value);
            Assert.Equal(text, slider.Text);

            slider.Value = 7;
            Assert.Equal("7", slider.Text);
            slider.Value = 0;
            Assert.Equal("", slider.Text);
        });
    }
}
