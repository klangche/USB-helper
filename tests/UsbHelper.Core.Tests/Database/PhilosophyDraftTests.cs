using System.Text.Json;
using System.Text.RegularExpressions;
using UsbHelper.Core.Database;

namespace UsbHelper.Core.Tests.Database;

/// <summary>A philosophy's answers written as a readable file and read back (#400).</summary>
public partial class PhilosophyDraftTests
{
    private static Dictionary<string, string> RealFiles() =>
        Directory.EnumerateFiles(RealDatabaseV4Tests.Folder(), "*.yaml", SearchOption.AllDirectories)
            .ToDictionary(path => Path.GetRelativePath(RealDatabaseV4Tests.Folder(), path).Replace('\\', '/'), File.ReadAllText);

    // The database with the draft in place of every version of its philosophy.
    private static HardwareDatabase WithDraft(PhilosophyDraft draft, Dictionary<string, string>? files = null)
    {
        files ??= RealFiles();
        var standard = HardwareDatabase.LoadV4(files).StandardCounts;
        foreach (var version in files.Keys.Where(file => Regex.IsMatch(file, $@"^guides/{draft.Id}(-\d{{4}}-\d{{2}}-\d{{2}})?\.yaml$")).ToList())
        {
            files.Remove(version);
        }
        files[$"guides/{draft.FileName}"] = draft.ToYaml(standard);
        return HardwareDatabase.LoadV4(files);
    }

    // What a guide judges and shows, without line numbers; the rules in a fixed order.
    private static string Answers(Guide guide) => LineNumbers().Replace(JsonSerializer.Serialize(new
    {
        guide.Name,
        guide.Selectable,
        guide.ProAv,
        Measures = guide.MeasureDefinitions.OrderBy(each => each.Key, StringComparer.Ordinal).ToList(),
        Rules = guide.Rules.OrderBy(rule => rule.Selector, StringComparer.Ordinal).ToList(),
        guide.SourceDefinitions,
        guide.CableNotes,
        guide.CableModels,
        guide.SignedOff,
        Draft = PhilosophyDraft.From(guide) is var draft ? new { draft.Own, draft.Basis, draft.Requires, draft.Notes } : null,
    }), "");

    [GeneratedRegex("\"\\w*Line\":\\d+,?")]
    private static partial Regex LineNumbers();

    // #434: every cable type the written comment names loads as a cable note's and a cable model's type.
    [Fact]
    public void EveryCableTypeTheCommentNamesLoads()
    {
        var named = PhilosophyDraft.CableTypeComment["the cable type: ".Length..].Replace(" or ", ", ", StringComparison.Ordinal)
            .Split(", ");
        Assert.Equal(UsbHelper.Core.Topology.CableMark.Kinds, named);
        foreach (var kind in named)
        {
            var draft = PhilosophyDraft.From(HardwareDatabase.LoadV4(RealFiles()).Guides["purelink"]);
            draft.CableNotes = [.. draft.CableNotes.Select(note => note with { Type = kind })];
            draft.CableModels = [.. draft.CableModels.Select(model => model with { Type = kind })];
            Assert.NotEmpty(draft.CableNotes);
            Assert.NotEmpty(draft.CableModels);

            var guide = WithDraft(draft).Guides["purelink"];

            Assert.All(guide.CableNotes, note => Assert.Equal(kind, note.Type));
            Assert.All(guide.CableModels, model => Assert.Equal(kind, model.Type));
            Assert.Contains("# " + PhilosophyDraft.CableTypeComment, draft.ToYaml(HardwareDatabase.LoadV4(RealFiles()).StandardCounts),
                StringComparison.Ordinal);
        }
    }

    public static TheoryData<string> RealIds() => [.. HardwareDatabase.LoadV4(RealFiles()).Guides.Keys.Order(StringComparer.Ordinal)];

    // Each real philosophy, From -> ToYaml -> load, judges and reads as the original.
    [Theory]
    [MemberData(nameof(RealIds))]
    public void EachRealPhilosophyRoundTrips(string id)
    {
        var original = HardwareDatabase.LoadV4(RealFiles()).Guides[id];

        var again = WithDraft(PhilosophyDraft.From(original)).Guides[id];

        Assert.Equal(Answers(original), Answers(again));
        Assert.Equal(original.File, again.File);
    }

    // The written file is in the readable layout and passes its lint: block style, a comment on every key.
    [Theory]
    [MemberData(nameof(RealIds))]
    public void TheWrittenFileIsReadableAndPassesTheLint(string id)
    {
        var db = HardwareDatabase.LoadV4(RealFiles());
        var yaml = PhilosophyDraft.From(db.Guides[id]).ToYaml(db.StandardCounts);

        Assert.True(GuideLayout.IsReadable(ProfileFileReader.Read(yaml, $"guides/{id}.yaml", [])!));
        Assert.Empty(ReadableLayoutTests.LintProblems(yaml));
        Assert.Contains("# How to edit", yaml, StringComparison.Ordinal);
    }

    [Fact]
    public void TheFileIsNamedWithTheSignOffDate()
    {
        var draft = new PhilosophyDraft { Id = "mine" };
        Assert.Null(draft.FileName);

        draft.SignedOff = new GuideSignOff("Ann", null, null, new DateOnly(2026, 12, 1));
        Assert.Equal("mine-2026-12-01.yaml", draft.FileName);
    }

    private static PhilosophyDraft Manufacturer() => new()
    {
        Id = "maker",
        Name = "Maker",
        ProAv = true,
        Measures = [HardwareDatabase.LoadV4(RealFiles()).Guides["ochno"].MeasureDefinitions["chain"]],
        Rules = [new GuideRule("chain", null, [], [], null, 5, false, false, null, null, "", 0)],
        SignedOff = new GuideSignOff("Ann", null, "Maker", new DateOnly(2026, 12, 1)),
    };

    [Fact]
    public void AManufacturerWithoutASourceOrQuoteListsThoseProblems()
    {
        var problems = Manufacturer().Problems();

        Assert.Contains(problems, problem => problem.Question == "Source" && problem.Message.Contains("source its numbers come from", StringComparison.Ordinal));
        Assert.Contains(problems, problem => problem.Question == "Limit 'chain'" && problem.Message.StartsWith("The limit for chain needs the manufacturer's exact words", StringComparison.Ordinal));
    }

    [Fact]
    public void AMissingSignOffAndAnEmptyLimitAreProblems()
    {
        var draft = Manufacturer();
        draft.ProAv = false;
        draft.SignedOff = null;
        draft.Rules = [new GuideRule("chain", "usb2", ["camera"], [], null, null, false, false, null, null, "", 0)];

        Assert.Equal(
            [new DraftProblem("Limit 'chain'", "The limit for chain on USB 2 for camera needs a recommended number, a maximum or both."),
             new DraftProblem("Sign-off", "Who approves this version, and on which date.")],
            draft.Problems());
    }

    // The files hold whole numbers only, so a length of 15.5 m is a problem before it is saved, not a broken file after.
    [Fact]
    public void ACableLengthIsWholeMetres()
    {
        var draft = Manufacturer();
        draft.ProAv = false;
        draft.CableModels = [new CableModel("Half", "active", 15.5, null, null, null, HostAllowed: true, null, null)];

        Assert.Contains(new DraftProblem("Cables", "Cable model 'Half': the length is whole metres, above 0."), draft.Problems());
    }

    [Fact]
    public void AFilledInDraftHasNoProblems()
    {
        var db = HardwareDatabase.LoadV4(RealFiles());
        Assert.All(db.Guides.Values, guide => Assert.Empty(PhilosophyDraft.From(guide).Problems()));
    }

    // The special cases the issue names: a camera rule, a usb2 rule, an 'on windows/arm' rule, own counting with a weight
    // and a cable model that may not be the host cable; and what the readable form cannot hold (HID, several systems).
    [Fact]
    public void SpecialCasesAreWrittenAndReadBack()
    {
        var files = RealFiles();
        var chain = HardwareDatabase.LoadV4(files).Guides["ochno"].MeasureDefinitions["chain"];
        var hops = new GuideMeasure("hops", ["hub", "marked_hub"], new Dictionary<string, int> { ["hub"] = 2 }, ["detected"], null, 0);
        GuideRule Rule(string measure, string? bus, string[] devices, string[] on, long? recommended, long? max, bool maxNone = false) =>
            new(measure, bus, devices, on, recommended, max, false, maxNone, null, null, "guides/special-2026-12-01.yaml", 0);
        var draft = new PhilosophyDraft
        {
            Id = "special",
            Name = "Special: \"quoted\" # and more",
            Measures = [chain, hops],
            Rules =
            [
                Rule("chain", null, [], [], 4, 5),
                Rule("chain", null, ["camera"], [], 2, 3),
                Rule("chain", "usb2", [], [], null, 4),
                Rule("chain", null, [], ["windows/arm"], 3, null, maxNone: true),
                Rule("chain", "usb3", ["audio"], ["macos"], 1, 2),
                Rule("hops", null, ["hid"], [], null, 6),
                Rule("hops", null, [], ["windows", "macos"], null, 8),
            ],
            CableModels = [new CableModel("Long cable", "active_optical", 15, null, 0, 0, HostAllowed: false, "not from the computer", null)],
            Notes = ["A note with: a colon, [brackets] and \"quotes\"."],
            SignedOff = new GuideSignOff("Ann (owner)", "Tester", null, new DateOnly(2026, 12, 1)),
        };

        var guide = WithDraft(draft, files).Guides["special"];

        Assert.Equal(draft.Name, guide.Name);
        Assert.Equal(draft.Rules.Select(rule => rule.Selector).Order(StringComparer.Ordinal), guide.Rules.Select(rule => rule.Selector).Order(StringComparer.Ordinal));
        Assert.Equal(draft.Rules.OrderBy(rule => rule.Selector).Select(rule => (rule.Recommended, rule.Max, rule.MaxNone)),
            guide.Rules.OrderBy(rule => rule.Selector).Select(rule => (rule.Recommended, rule.Max, rule.MaxNone)));
        Assert.Equal(2, guide.MeasureDefinitions["hops"].Weight("hub"));
        Assert.Equal(1, guide.MeasureDefinitions["hops"].Weight("marked_hub"));
        var model = Assert.Single(guide.CableModels);
        Assert.False(model.HostAllowed);
        Assert.Equal(15, model.Length);
        Assert.Equal(draft.Notes, PhilosophyDraft.From(guide).Notes);
        Assert.Empty(ReadableLayoutTests.LintProblems(draft.ToYaml(HardwareDatabase.LoadV4(files).StandardCounts)));
    }

    // Review of #414: what a wizard draft may hold that a loaded guide never does.
    [Fact]
    public void TwoLimitsWithTheSameScopeAreAProblem()
    {
        var draft = Manufacturer();
        draft.ProAv = false;
        draft.Rules = [.. draft.Rules, draft.Rules[0] with { Max = 6 }];

        Assert.Contains(new DraftProblem("Limit 'chain'", "The limit for chain is given 2 times; keep one."), draft.Problems());
    }

    [Fact]
    public void ANameWithALineBreakAndIdsThatAreNotKeysAreProblems()
    {
        var draft = Manufacturer();
        draft.Name = "Name\nTwo";
        draft.Sources = [new GuideSource("my src: x", null, "Title", null, null, null)];
        draft.Measures = [new GuideMeasure("my count", ["hub"], new Dictionary<string, int>(), [], null, 0)];

        var problems = draft.Problems();

        Assert.Contains(new DraftProblem("Name", "The name is one line."), problems);
        Assert.Contains(problems, problem => problem.Question == "Source" && problem.Message.StartsWith("The source's short name 'my src: x'", StringComparison.Ordinal));
        Assert.Contains(problems, problem => problem.Question == "Counts" && problem.Message.StartsWith("The count's name 'my count'", StringComparison.Ordinal));
    }

    // Line breaks, a blank line, Windows line ends, a double space where a line is wrapped and a tab before '#' all read
    // back as written; and a draft with only an own count and a HID rule, so no readable key, reads back the same too.
    [Fact]
    public void TextReadsBackAsWrittenInEveryForm()
    {
        var files = RealFiles();
        var wrap = new string('a', 90) + "  b";
        var draft = new PhilosophyDraft
        {
            Id = "texts",
            Name = "Word\t#x",
            Measures = [new GuideMeasure("hops", ["hub", "marked_hub"], new Dictionary<string, int> { ["hub"] = 2 }, [], null, 0)],
            Rules = [new GuideRule("hops", null, ["hid"], [], null, 6, false, false, null, null, "", 0)],
            Notes = ["line one\nline two", "para\n\npara2", "a\r\nb", wrap, "A note."],
            SignedOff = new GuideSignOff("Ann", null, null, new DateOnly(2026, 12, 1)),
        };
        Assert.Empty(draft.Problems());

        var guide = WithDraft(draft, files).Guides["texts"];

        Assert.Equal("Word\t#x", guide.Name);
        Assert.Equal(["line one\nline two", "para\n\npara2", "a\nb", wrap, "A note."], PhilosophyDraft.From(guide).Notes);
        Assert.Empty(ReadableLayoutTests.LintProblems(draft.ToYaml(HardwareDatabase.LoadV4(files).StandardCounts)));
    }
}
