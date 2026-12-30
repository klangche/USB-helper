using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace UsbHelper.Core.Database;

/// <summary>A source and the exact words a philosophy is built on (<c>basis</c>, #327).</summary>
public sealed record DraftBasis(string? Source, string? Quote);

/// <summary>Something that stops a draft from being saved (#400), tied to the wizard's question it belongs to.</summary>
/// <param name="Question">The question to go back to, for example "Source" or "Limit 'chain'".</param>
public sealed record DraftProblem(string Question, string Message);

/// <summary>
/// A philosophy's answers (#400, part of the wizard, #387): every feature of the v4 format as plain data, filled from a
/// loaded guide (<see cref="From"/>) and written back as a file in the readable layout (<see cref="ToYaml"/>, #386). What
/// the readable layout cannot hold (an own count with weights, a rule for HID or for several platforms at once) is
/// written in the full form next to it, which the readable layout keeps (<see cref="GuideLayout.Expand"/>).
/// </summary>
public sealed partial class PhilosophyDraft
{
    /// <summary>The id: the file name before the date, in lower case.</summary>
    public string Id { get; set; } = "";

    public string Name { get; set; } = "";

    public bool Selectable { get; set; } = true;

    /// <summary>A ProAV philosophy, marked in the menu (<c>proav: 1</c>).</summary>
    public bool ProAv { get; set; }

    /// <summary>The owner's own numbers (<c>own: true</c>): a ProAV philosophy that quotes no manufacturer.</summary>
    public bool Own { get; set; }

    /// <summary>A manufacturer's philosophy: ProAV and not <see cref="Own"/>, so every limit quotes its source.</summary>
    public bool IsManufacturer => ProAv && !Own;

    public DraftBasis? Basis { get; set; }

    /// <summary>The philosophy's own page (#417); null for none.</summary>
    public string? Link { get; set; }

    /// <summary>What it covers (#418): platforms or platform/chip; null for all.</summary>
    public List<string>? OperatingSystems { get; set; }

    /// <summary>What the philosophy needs from the app (<c>requires</c>): path elements or device kinds.</summary>
    public List<string> Requires { get; set; } = [];

    public List<GuideSource> Sources { get; set; } = [];

    /// <summary>The counts, standard ones (<c>counts: chain</c>) and own ones with their weights.</summary>
    public List<GuideMeasure> Measures { get; set; } = [];

    /// <summary>The limits, each with its scope (bus, device kinds, platforms), numbers, quote and source.</summary>
    public List<GuideRule> Rules { get; set; } = [];

    public List<CableNote> CableNotes { get; set; } = [];

    public List<CableModel> CableModels { get; set; } = [];

    /// <summary>Background, kept word for word.</summary>
    public List<string> Notes { get; set; } = [];

    public GuideSignOff? SignedOff { get; set; }

    /// <summary>The answers of a loaded v4 guide.</summary>
    public static PhilosophyDraft From(Guide guide)
    {
        var root = guide.Root;
        var basis = root.Find("basis");
        return new PhilosophyDraft
        {
            Id = guide.Id,
            Name = guide.Name,
            Selectable = guide.Selectable,
            ProAv = guide.ProAv,
            Own = root.Find("own")?.Scalar is true,
            Basis = basis == null ? null : new DraftBasis(basis.Find("source")?.Scalar as string, basis.Find("quote")?.Scalar as string),
            Link = root.Find("link")?.Scalar as string,
            OperatingSystems = guide.OperatingSystems?.ToList(),
            // microphone and speaker are written from the rules, so they are not the author's to keep.
            Requires = [.. (root.Find("requires")?.Items.Select(item => item.Scalar).OfType<string>() ?? []).Except(GuideReaderV4.AudioDirectionKinds)],
            Sources = [.. guide.SourceDefinitions.Values],
            Measures = [.. guide.MeasureDefinitions.Values],
            Rules = [.. guide.Rules],
            CableNotes = [.. guide.CableNotes],
            CableModels = [.. guide.CableModels],
            Notes = [.. root.Find("notes")?.Items.Select(item => item.Scalar).OfType<string>() ?? []],
            SignedOff = guide.SignedOff,
        };
    }

    /// <summary>A source's entry for a web page or a PDF at <paramref name="url"/>, named as the reader names it (#333).</summary>
    public static SourceFile FileFor(Uri url, bool isPdf) => new(GuideReaderV4.DefaultName(url), url, isPdf, null, null);

    /// <summary>
    /// The load check (#403): <paramref name="yaml"/>, this draft's file, read as the database reads a philosophy, with
    /// its file name and id. Empty when it loads; else every error, with its line.
    /// </summary>
    public IReadOnlyList<DatabaseError> LoadErrors(HardwareDatabase database, string yaml)
    {
        try
        {
            Load(database, yaml);
            return [];
        }
        catch (DatabaseException e)
        {
            return e.Errors;
        }
    }

    /// <summary><paramref name="yaml"/>, this draft's file, read as the database reads a philosophy (#403).</summary>
    /// <exception cref="DatabaseException">The file has one or more problems, each with its line.</exception>
    public Guide Load(HardwareDatabase database, string yaml) =>
        database.ReadGuideVersionsV4(new Dictionary<string, string> { [FileName ?? $"{Id}.yaml"] = yaml }, Id);

    /// <summary>
    /// A philosophy file as a manufacturer sends it (#376), read as the database reads it: the id is the file name before
    /// its date, <c>&lt;id&gt;-&lt;YYYY-MM-DD&gt;.yaml</c>, as the database names its versions. A name without a date is
    /// read as is, and the reader says why; a name that does not end in <c>.yaml</c> is an error of its own.
    /// </summary>
    /// <exception cref="DatabaseException">The file has one or more problems, each with its line.</exception>
    public static Guide LoadFile(HardwareDatabase database, string fileName, string yaml)
    {
        if (!fileName.EndsWith(".yaml", StringComparison.Ordinal) || fileName.Length == ".yaml".Length)
        {
            throw new DatabaseException([new DatabaseError(fileName, 0, "A philosophy file is named <id>-<YYYY-MM-DD>.yaml, in lower case, with the date of its sign-off.")]);
        }
        var id = HardwareDatabase.GuideVersion(fileName[..^".yaml".Length]).Id;
        return database.ReadGuideVersionsV4(new Dictionary<string, string> { [fileName] = yaml }, id);
    }

    /// <summary>The file name, <c>&lt;id&gt;-&lt;YYYY-MM-DD&gt;.yaml</c>, dated with the sign-off (#389); null without one.</summary>
    public string? FileName => SignedOff is { } signOff ? $"{Id}-{signOff.Date:yyyy-MM-dd}.yaml" : null;

    /// <summary>What stops a save, each tied to its question; empty when the draft can be saved.</summary>
    public IReadOnlyList<DraftProblem> Problems()
    {
        var problems = new List<DraftProblem>();
        if (string.IsNullOrWhiteSpace(Name))
        {
            problems.Add(new("Name", "The philosophy needs a name."));
        }
        else if (Name.Contains('\n', StringComparison.Ordinal) || Name.Contains('\r', StringComparison.Ordinal))
        {
            problems.Add(new("Name", "The name is one line."));
        }
        if (!IdPattern().IsMatch(Id))
        {
            problems.Add(new("Name", "The file name needs an id in lower case letters, digits and dashes."));
        }
        // Source and count ids are keys in the file: short names without spaces or punctuation that YAML reads otherwise.
        foreach (var source in Sources.Where(source => !KeyPattern().IsMatch(source.Id)))
        {
            problems.Add(new("Source", $"The source's short name '{source.Id}' uses letters, digits, '-', '_' and '.' only."));
        }
        foreach (var measure in Measures.Where(measure => !KeyPattern().IsMatch(measure.Id)))
        {
            problems.Add(new("Counts", $"The count's name '{measure.Id}' uses letters, digits, '-', '_' and '.' only."));
        }
        if (IsManufacturer && Sources.Count == 0)
        {
            problems.Add(new("Source", "A manufacturer's philosophy needs the source its numbers come from."));
        }
        if (IsManufacturer && (Basis?.Source == null || string.IsNullOrWhiteSpace(Basis.Quote)))
        {
            problems.Add(new("Source", "A manufacturer's philosophy needs the words it is built on: its source and the exact quote."));
        }
        if (Measures.Count == 0)
        {
            problems.Add(new("Counts", "Pick at least one count, for example tiers or chain."));
        }
        // One limit per count and scope, as the reader asks: the file would keep only the first.
        foreach (var twice in Rules.GroupBy(rule => rule.Selector).Where(group => group.Count() > 1))
        {
            problems.Add(new($"Limit '{twice.First().Measure}'", $"{Where(twice.First())} is given {twice.Count()} times; keep one."));
        }
        foreach (var rule in Rules)
        {
            var question = $"Limit '{rule.Measure}'";
            if (!Measures.Any(measure => measure.Id == rule.Measure))
            {
                problems.Add(new(question, $"'{rule.Measure}' is not one of the counts."));
            }
            if (rule.Recommended == null && rule.Max == null && !rule.RecommendedNone && !rule.MaxNone)
            {
                problems.Add(new(question, $"{Where(rule)} needs a recommended number, a maximum or both."));
            }
            if (IsManufacturer && (rule.Source == null || string.IsNullOrWhiteSpace(rule.Quote)))
            {
                problems.Add(new(question, $"{Where(rule)} needs the manufacturer's exact words and their source."));
            }
            if (rule.Source != null && Sources.All(source => source.Id != rule.Source))
            {
                problems.Add(new(question, $"{Where(rule)} names the source '{rule.Source}', which is not one of the sources."));
            }
        }
        // The database's files hold whole numbers only (ProfileFileReader): a length of 15.5 m could not be read back.
        foreach (var model in CableModels.Where(model => model.Length <= 0 || model.Length != Math.Floor(model.Length)))
        {
            problems.Add(new("Cables", $"Cable model '{model.Name}': the length is whole metres, above 0."));
        }
        foreach (var measure in Measures.Where(measure => measure.CableMetresPerTier.Values.Any(metres => metres <= 0 || metres != Math.Floor(metres))))
        {
            problems.Add(new("Active cables", $"'{measure.Id}': the metres per tier are whole metres, above 0."));
        }
        if (SignedOff == null || string.IsNullOrWhiteSpace(SignedOff.By))
        {
            problems.Add(new("Sign-off", "Who approves this version, and on which date."));
        }
        return problems;
    }

    // "The limit for chain on USB 2 for cameras", as a problem names a rule.
    private static string Where(GuideRule rule) =>
        $"The limit for {rule.Measure}" + (rule.Bus != null ? $" on {(rule.Bus == "usb2" ? "USB 2" : "USB 3")}" : "")
        + (rule.Devices.Count > 0 ? $" for {string.Join(" and ", rule.Devices)}" : "") + (rule.On.Count > 0 ? $" on {string.Join(", ", rule.On)}" : "");

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex IdPattern();

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9_.-]*$")]
    private static partial Regex KeyPattern();
}
