using UsbHelper.App.ViewModels;
using UsbHelper.Core.Database;

namespace UsbHelper.App.Tests;

/// <summary>
/// The wizard's last sections and its save (#403): every real philosophy opened in the wizard gives the same file, a
/// manufacturer philosophy needs its sources and quotes, and the review ties each problem to its question.
/// </summary>
public class PhilosophyWizardSaveTests
{
    private static readonly HardwareDatabase Database = DatabaseFormats.Read(4, EmbeddedDatabase.Files()[4]);

    public static TheoryData<string> RealIds() => [.. Database.Guides.Keys.Order(StringComparer.Ordinal)];

    private static WizardQuestion Question(PhilosophyWizardViewModel wizard, string key) => wizard.Questions.Single(question => question.Key == key);

    [Theory]
    [MemberData(nameof(RealIds))]
    public void EachRealPhilosophyGivesTheSameFileThroughTheWizard(string id)
    {
        var draft = PhilosophyDraft.From(Database.Guides[id]);
        var wizard = PhilosophyWizardViewModel.From(draft, Database);
        Assert.Equal(draft.ToYaml(Database.StandardCounts), wizard.ToDraft().ToYaml(Database.StandardCounts));

        // The same philosophy as the database loaded: its own page and what it covers too (#417, #418).
        var saved = wizard.ToDraft();
        saved.Id = id;
        var loaded = saved.Load(Database, saved.ToYaml(Database.StandardCounts));
        var original = Database.Guides[id];
        Assert.Equal(original.Root.Find("link")?.Scalar, loaded.Root.Find("link")?.Scalar);
        Assert.Equal(original.OperatingSystems, loaded.OperatingSystems);
        Assert.Equal(original.Rules.Select(rule => rule.Selector), loaded.Rules.Select(rule => rule.Selector));

        // The same through the draft kept on closing (#402).
        var again = PhilosophyWizardViewModel.FromDraft(wizard.DraftJson(), Database);
        Assert.Equal(draft.ToYaml(Database.StandardCounts), again.ToDraft().ToYaml(Database.StandardCounts));
    }

    // A loaded philosophy that assumes a number of hubs (Crestron: 1) has that button picked (#457 review).
    [Fact]
    public void ALoadedNumberOfHubsPicksAssume()
    {
        var wizard = PhilosophyWizardViewModel.From(PhilosophyDraft.From(Database.Guides["crestron"]), Database);
        Assert.True(wizard.IfUnknownAssume);
        Assert.Equal("1", wizard.IfUnknown);
    }

    // A new philosophy starts from the USB-IF standard: tiers, max 7, every system; only the type, name and sign-off are left.
    [Fact]
    public void ANewPhilosophyStartsFromTheUsbIfStandard()
    {
        var wizard = PhilosophyWizardViewModel.FromDraft(null, Database);
        Assert.Null(wizard.IsManufacturer);
        Assert.Equal("", wizard.Name);
        Assert.Equal("", wizard.OperatingSystems);
        Assert.True(wizard.Tiers);
        Assert.Equal("7", wizard.Limit("tiers").Max);
        Assert.Equal("measured", wizard.IfUnknown);
        Assert.Equal("", wizard.SignBy);
        Assert.Equal("type", wizard.Current!.Key);

        wizard.IsManufacturer = false;
        wizard.Name = "Mine";
        wizard.SignBy = "Me";
        wizard.GoTo("review");
        Assert.Empty(wizard.Problems.Select(problem => $"{problem.Question}: {problem.Text}"));
        Assert.True(wizard.SaveCommand.CanExecute(null));
    }

    [Theory]
    [MemberData(nameof(RealIds))]
    public void EachRealPhilosophyIsCompleteAndHasNoProblem(string id)
    {
        var wizard = PhilosophyWizardViewModel.From(PhilosophyDraft.From(Database.Guides[id]), Database);
        wizard.GoTo("review");
        Assert.Empty(wizard.Problems.Select(problem => $"{problem.Question}: {problem.Text}"));
        Assert.True(wizard.IsComplete, string.Join(", ", wizard.Questions.Where(q => q.IsRequired && !q.IsAnswered).Select(q => q.Key)));
        Assert.True(wizard.SaveCommand.CanExecute(null));
    }

    // A small manufacturer philosophy, answered from the start.
    private static PhilosophyWizardViewModel Manufacturer()
    {
        var wizard = new PhilosophyWizardViewModel(Database) { IsManufacturer = true, Name = "Acme", Id = "acme", Room = true };
        wizard.AddSourceCommand.Execute(null);
        (wizard.Sources[0].Id, wizard.Sources[0].Link) = ("acme", "https://example.com/usb");
        (wizard.BasisSource, wizard.BasisQuote) = ("acme", "Up to four hubs.");
        (wizard.Limit("room").Max, wizard.Limit("room").Source, wizard.Limit("room").Quote) = ("4", "acme", "Up to four hubs.");
        (wizard.SignBy, wizard.SignCompany, wizard.SignDate) = ("Ann", "Acme", "2026-12-01");
        return wizard;
    }

    [Fact]
    public void AManufacturerPhilosophyIsExportedWithItsDatedName()
    {
        var wizard = Manufacturer();
        WizardExport? export = null;
        wizard.ExportRequested += (_, e) => export = e;
        wizard.GoTo("review");
        Assert.Empty(wizard.Problems);
        wizard.SaveCommand.Execute(null);
        Assert.Equal("acme-2026-12-01.yaml", export!.FileName);
        Assert.Empty(wizard.ToDraft().LoadErrors(Database, export.Yaml));
        Assert.Contains("proav: 1", export.Yaml, StringComparison.Ordinal);
    }

    [Fact]
    public void AManufacturerPhilosophyCannotBeSavedWithoutASourceAndAQuoteForEveryLimit()
    {
        var wizard = Manufacturer();
        wizard.Limit("room").Quote = "";
        wizard.GoTo("review");
        Assert.Contains(wizard.Problems, problem => problem.Question == "limit:room");
        Assert.False(wizard.SaveCommand.CanExecute(null));

        wizard.Limit("room").Quote = "Up to four hubs.";
        wizard.Sources.Clear();
        wizard.GoTo("review");
        Assert.Contains(wizard.Problems, problem => problem.Question == "source");
        Assert.False(wizard.SaveCommand.CanExecute(null));

        // Clicking a problem goes to its question.
        wizard.Problems.First(problem => problem.Question == "source").Go.Execute(null);
        Assert.Equal("source", wizard.Current!.Key);
    }

    [Fact]
    public void ACustomPhilosophyIsSavedAsCustomWithTheDate()
    {
        var wizard = new PhilosophyWizardViewModel(Database) { IsManufacturer = false, Name = "Mine", Tiers = true };
        wizard.Limit("tiers").Max = "6";
        (wizard.SignBy, wizard.SignDate) = ("Me", "2026-12-02");
        (string File, string Yaml)? saved = null;
        wizard.Saver = (file, yaml) =>
        {
            saved = (file, yaml);
            return null;
        };
        var closed = false;
        wizard.Saved += (_, _) => closed = true;
        wizard.SaveCommand.Execute(null);
        Assert.Equal("custom-2026-12-02.yaml", saved!.Value.File);
        Assert.True(closed);
        var custom = CustomGuide.LoadV4(Database, new Dictionary<string, string> { [saved.Value.File] = saved.Value.Yaml });
        Assert.Equal("Mine", custom.Name);
    }

    [Fact]
    public void MicrophoneAndSpeakerLimitsSayTheyNeedANewerApp()
    {
        var wizard = new PhilosophyWizardViewModel(Database) { IsManufacturer = false, Name = "Split", Tiers = true };
        wizard.Limit("tiers").Max = "6";
        wizard.AddSpecialCommand.Execute(null);
        (wizard.SpecialCases[0].Measure, wizard.SpecialCases[0].Devices, wizard.SpecialCases[0].Max) = ("tiers", "microphone", "4");
        wizard.AddSpecialCommand.Execute(null);
        (wizard.SpecialCases[1].Measure, wizard.SpecialCases[1].Devices, wizard.SpecialCases[1].Max) = ("tiers", "speaker", "5");
        (wizard.SignBy, wizard.SignDate) = ("Me", "2026-12-30");

        wizard.GoTo("review");
        Assert.Empty(wizard.Problems.Select(problem => problem.Text));
        var loaded = CustomGuide.LoadV4(Database, new Dictionary<string, string> { [wizard.FileName!] = wizard.Yaml });
        Assert.Empty(loaded.Unsupported);
        Assert.Contains(loaded.Rules, rule => rule.Max == 4 && rule.Devices.SequenceEqual(["microphone"]));
        Assert.Contains(loaded.Rules, rule => rule.Max == 5 && rule.Devices.SequenceEqual(["speaker"]));
        Assert.Contains("requires:", wizard.Yaml);
        Assert.Empty(PhilosophyDraft.From(loaded).Requires);
    }

    [Fact]
    public void SpecialCasesCablesRequiresAndNotesAreWritten()
    {
        var wizard = new PhilosophyWizardViewModel(Database) { IsManufacturer = false, Name = "All", Chain = true, Tiers = true };
        wizard.Limit("chain").Max = "5";
        wizard.Limit("tiers").Recommended = "none";
        wizard.AddSpecialCommand.Execute(null);
        (wizard.SpecialCases[0].Measure, wizard.SpecialCases[0].Devices, wizard.SpecialCases[0].Bus, wizard.SpecialCases[0].Max) = ("chain", "camera", "usb2", "3");
        wizard.AddSpecialCommand.Execute(null);
        (wizard.SpecialCases[1].Measure, wizard.SpecialCases[1].Devices, wizard.SpecialCases[1].On, wizard.SpecialCases[1].Max) = ("tiers", "hid", "windows", "7");
        (wizard.Usb2Metres, wizard.Usb3Metres) = ("5", "3");
        wizard.AddCableNoteCommand.Execute(null);
        (wizard.CableNotes[0].Bus, wizard.CableNotes[0].Text) = ("usb3", "Passive about 2 m.");
        wizard.AddCableModelCommand.Execute(null);
        (wizard.CableModels[0].Name, wizard.CableModels[0].Length, wizard.CableModels[0].Hubs, wizard.CableModels[0].Host) = ("X-10", "10", "0", false);
        wizard.Notes = "First note.\n\nSecond note.";
        (wizard.SignBy, wizard.SignDate) = ("Me", "2026-12-03");

        var draft = wizard.ToDraft();
        Assert.Equal(["chain", "tiers"], draft.Measures.Select(measure => measure.Id));
        Assert.Equal(5, draft.Measures[1].CableMetresPerTier["usb2"]);
        Assert.Equal(4, draft.Rules.Count);
        Assert.Contains(draft.Rules, rule => rule is { Measure: "chain", Bus: "usb2", Max: 3 } && rule.Devices.SequenceEqual(["camera"]));
        Assert.Contains(draft.Rules, rule => rule is { Measure: "tiers", RecommendedNone: true });
        Assert.Equal(["First note.", "Second note."], draft.Notes);
        Assert.False(draft.CableModels[0].HostAllowed);

        wizard.GoTo("review");
        Assert.Empty(wizard.Problems.Select(problem => problem.Text));
        var loaded = CustomGuide.LoadV4(Database, new Dictionary<string, string> { [wizard.FileName!] = wizard.Yaml });
        Assert.Equal(4, loaded.Rules.Count);
        Assert.Equal(["First note.", "Second note."], PhilosophyDraft.From(loaded).Notes);
    }

    [Fact]
    public void AnOwnCountWithWeightsIsWrittenUnderMeasures()
    {
        var wizard = new PhilosophyWizardViewModel(Database) { IsManufacturer = false, Name = "Weights" };
        wizard.AddOwnCountCommand.Execute(null);
        (wizard.OwnCounts[0].Id, wizard.OwnCounts[0].Elements, wizard.OwnCounts[0].Weights) = ("load", "computer_hub, hub, marked_hub", "marked_hub=2");
        Assert.Contains(wizard.Questions, question => question.Key == "limit:load");
        Assert.Contains(wizard.Questions, question => question.Key == "hubs.unknown");
        wizard.Limit("load").Max = "6";
        (wizard.SignBy, wizard.SignDate) = ("Me", "2026-12-04");
        wizard.GoTo("review");
        Assert.Empty(wizard.Problems.Select(problem => problem.Text));
        Assert.Contains("measures:", wizard.Yaml, StringComparison.Ordinal);
        var loaded = CustomGuide.LoadV4(Database, new Dictionary<string, string> { [wizard.FileName!] = wizard.Yaml });
        Assert.Equal(2, loaded.MeasureDefinitions["load"].Weights["marked_hub"]);

        // A wrong element or weight is a problem of the counts question.
        wizard.OwnCounts[0].Weights = "marked_hub=two";
        wizard.OwnCounts[0].Elements = "hub, cables";
        wizard.GoTo("review");
        Assert.Equal(2, wizard.Problems.Count(problem => problem.Question == "counts"));
    }

    [Fact]
    public void AWrongNumberIsAProblemOfItsQuestionAndTheOpenFlagsAreListed()
    {
        var wizard = Manufacturer();
        wizard.Limit("room").Max = "four";
        wizard.GoTo("name");
        wizard.FlagCommand.Execute(null);
        wizard.GoTo("review");
        Assert.Contains(wizard.Problems, problem => problem.Question == "limit:room" && problem.Text.Contains("four", StringComparison.Ordinal));
        Assert.Contains(Question(wizard, "name").Title, wizard.OpenFlags, StringComparison.Ordinal);
    }

    [Fact]
    public void AnEditedSourceKeepsItsOtherEntriesAndQuotes()
    {
        var source = new GuideSource("doc", null, "Doc", null, null, null)
        {
            Files = [new SourceFile("Manual", new Uri("https://example.com/a.pdf"), true, "ab", 10), new SourceFile("Page", new Uri("https://example.com/p"), false, null, null)],
            Quotes = [new SourceQuote("Four.", "Manual", 3)],
        };
        Assert.Equal(source.Files, WizardSource.From(source).ToSource().Files);
        var edited = WizardSource.From(source);
        edited.Pdf = "https://example.com/b.pdf";
        var files = edited.ToSource().Files;
        Assert.Equal(["https://example.com/b.pdf", "https://example.com/p"], files.Select(file => file.Url!.ToString()));
        Assert.Equal(source.Quotes, edited.ToSource().Quotes);
    }

    // Review of #403: an edited PDF keeps its entry's name and place, so the quotes that name it still find it.
    [Fact]
    public void EditingAQuotedSourcesPdfKeepsItsQuotes()
    {
        var wizard = PhilosophyWizardViewModel.From(PhilosophyDraft.From(Database.Guides["extron"]), Database);
        var source = wizard.Sources.Single(source => source.Id == "whitepaper");
        Assert.NotEmpty(source.Original!.Quotes);
        source.Pdf = "https://example.com/rev2.pdf";
        wizard.GoTo("review");
        Assert.Empty(wizard.Problems.Select(problem => problem.Text));
        var written = wizard.ToDraft().Sources.Single(each => each.Id == source.Id);
        Assert.Equal(source.Original!.Files.Select(file => file.Name), written.Files.Select(file => file.Name));
        Assert.Contains(written.Files, file => file.Url?.ToString() == "https://example.com/rev2.pdf" && file.Sha256 == null);
    }

    // Review of #403: a link or PDF that is not a web address does not count, and the review says which.
    [Fact]
    public void ALinkThatIsNotAWebAddressIsAProblemOfTheSource()
    {
        var wizard = Manufacturer();
        wizard.Sources[0].Link = "";
        wizard.Sources[0].Pdf = "guide.pdf";
        Assert.False(wizard.Questions.Single(question => question.Key == "source").IsAnswered);
        wizard.GoTo("review");
        Assert.Contains(wizard.Problems, problem => problem.Question == "source" && problem.Text.Contains("guide.pdf", StringComparison.Ordinal));
    }

    // Review of #403: an own count with evidence of its own keeps it through the wizard and its draft.
    [Fact]
    public void AnOwnCountKeepsItsOwnEvidence()
    {
        var draft = PhilosophyDraft.From(Database.Guides["usb-helper"]);
        draft.Measures.Add(new GuideMeasure("load", ["computer_hub", "hub", "cable_length"], new Dictionary<string, int>(), ["detected"], 2, 0)
        {
            CableMetresPerTier = new Dictionary<string, double> { ["usb2"] = 4 },
        });
        draft.Rules.Add(new GuideRule("load", null, [], [], null, 6, false, false, null, null, "", 0));
        var wizard = PhilosophyWizardViewModel.From(draft, Database);
        Assert.Equal(("measured", "2", "4"), (wizard.OwnCounts[0].HubsFrom, wizard.OwnCounts[0].IfUnknown, wizard.OwnCounts[0].Usb2Metres));
        Assert.Equal(draft.ToYaml(Database.StandardCounts), wizard.ToDraft().ToYaml(Database.StandardCounts));
        Assert.Equal(draft.ToYaml(Database.StandardCounts), PhilosophyWizardViewModel.FromDraft(wizard.DraftJson(), Database).ToDraft().ToYaml(Database.StandardCounts));
    }

    // Review of #403: renaming an own count keeps its limit, and the draft holds no limit per keystroke.
    [Fact]
    public void RenamingAnOwnCountKeepsItsLimit()
    {
        var wizard = new PhilosophyWizardViewModel(Database) { IsManufacturer = false };
        wizard.AddOwnCountCommand.Execute(null);
        wizard.Limit("count1").Max = "3";
        foreach (var typed in new[] { "l", "lo", "load" })
        {
            wizard.OwnCounts[0].Id = typed;
        }
        Assert.Equal("3", wizard.Limit("load").Max);
        Assert.Contains(wizard.Questions, question => question.Key == "limit:load");
        var json = wizard.DraftJson();
        foreach (var gone in new[] { "count1", "\"l\"", "\"lo\"" })
        {
            Assert.DoesNotContain($"\"Measure\":{(gone.StartsWith('"') ? gone : $"\"{gone}\"")}", json, StringComparison.Ordinal);
        }
        Assert.Equal("3", PhilosophyWizardViewModel.FromDraft(json, Database).Limit("load").Max);
    }

    // A special case's problem goes to the special cases, not to the count's own limit.
    [Fact]
    public void ASpecialCasesProblemGoesToTheSpecialCases()
    {
        var wizard = Manufacturer();
        wizard.AddSpecialCommand.Execute(null);
        (wizard.SpecialCases[0].Measure, wizard.SpecialCases[0].Devices, wizard.SpecialCases[0].Max) = ("room", "camera", "3");
        wizard.GoTo("review");
        Assert.Contains(wizard.Problems, problem => problem.Question == "special");
        Assert.DoesNotContain(wizard.Problems, problem => problem.Question == "limit:room");
    }

    // Review of #403: a standard count with evidence of its own is kept as a count of its own, as the file writes it.
    [Fact]
    public void AStandardCountWithItsOwnEvidenceKeepsIt()
    {
        var draft = PhilosophyDraft.From(Database.Guides["ochno"]);
        var chain = draft.Measures.First(measure => measure.Id == "chain");
        draft.Measures[draft.Measures.IndexOf(chain)] = chain with { ComputerHubUnknown = 1 };
        draft.Measures.Add(new GuideMeasure("tiers", Database.StandardCounts["tiers"], new Dictionary<string, int>(), ["computer"], null, 0)
        {
            CableMetresPerTier = new Dictionary<string, double> { ["usb2"] = 5 },
        });
        draft.Rules.Add(new GuideRule("tiers", null, [], [], null, 7, false, false, "ochno", "seven", "", 0));
        var yaml = draft.ToYaml(Database.StandardCounts);
        Assert.Contains("measures:", yaml, StringComparison.Ordinal);

        var wizard = PhilosophyWizardViewModel.From(draft, Database);
        Assert.False(wizard.Tiers);
        Assert.Equal("tiers", wizard.OwnCounts.Single().Id);
        Assert.Equal(yaml, wizard.ToDraft().ToYaml(Database.StandardCounts));
        Assert.Equal(yaml, PhilosophyWizardViewModel.FromDraft(wizard.DraftJson(), Database).ToDraft().ToYaml(Database.StandardCounts));
        wizard.GoTo("review");
        Assert.DoesNotContain(wizard.Problems, problem => problem.Question == "counts");
    }

    // #417, #418: the philosophy's own page and what it covers are asked, written and checked.
    [Fact]
    public void TheOwnPageAndTheSystemsCoveredAreWritten()
    {
        var wizard = Manufacturer();
        (wizard.Link, wizard.OperatingSystems) = ("https://example.com/acme-usb", "windows, macos");
        var draft = wizard.ToDraft();
        var guide = draft.Load(Database, draft.ToYaml(Database.StandardCounts));
        Assert.Equal("https://example.com/acme-usb", guide.Link!.ToString());
        Assert.Equal(["windows", "macos"], guide.OperatingSystems);

        wizard.Link = "acme.com";
        wizard.GoTo("review");
        Assert.Contains(wizard.Problems, problem => problem.Question == "name" && problem.Text.Contains("acme.com", StringComparison.Ordinal));
    }
}
