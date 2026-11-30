using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using UsbHelper.App.Resources;
using UsbHelper.Core.Database;

namespace UsbHelper.App.ViewModels;

/// <summary>One question of the philosophy wizard (#402), in the list on the left.</summary>
/// <param name="Key">"type", "source", "counts", "limit:chain", "hubs.use" or "hubs.unknown".</param>
public sealed class WizardQuestion(string key, int section, string number, string title) : ObservableObject
{
    private bool isCurrent;
    private bool isFlagged;
    private bool isRequired;
    private bool isAnswered;

    public string Key { get; } = key;

    /// <summary>The section it is in, from 1: Type, Source, What you count, Limits, The computer's own hubs.</summary>
    public int Section { get; } = section;

    /// <summary>"3" for a section's only question, "4.1" for the first of several.</summary>
    public string Number { get; } = number;

    public string Title { get; } = title;

    public bool IsCurrent
    {
        get => isCurrent;
        set
        {
            if (SetField(ref isCurrent, value))
            {
                OnPropertyChanged(nameof(Mark));
            }
        }
    }

    public bool IsFlagged
    {
        get => isFlagged;
        set
        {
            if (SetField(ref isFlagged, value))
            {
                OnPropertyChanged(nameof(Mark));
            }
        }
    }

    /// <summary>It must be answered before the philosophy can be saved; the progress bar counts only these.</summary>
    public bool IsRequired
    {
        get => isRequired;
        set
        {
            if (SetField(ref isRequired, value))
            {
                OnPropertyChanged(nameof(Mark));
            }
        }
    }

    public bool IsAnswered
    {
        get => isAnswered;
        set
        {
            if (SetField(ref isAnswered, value))
            {
                OnPropertyChanged(nameof(Mark));
            }
        }
    }

    /// <summary>Its state in the list (#387): ● current, ⚑ flagged, ✓ done, ! needed but empty; nothing otherwise.</summary>
    public string Mark => IsCurrent ? "●" : IsFlagged ? "⚑" : IsAnswered ? "✓" : IsRequired ? "!" : "";
}

/// <summary>A source of the philosophy (#333): a web page and/or a PDF, with what it is.</summary>
public sealed class WizardSource : ObservableObject
{
    private string id = "";
    private string title = "";
    private string link = "";
    private string pdf = "";
    private string version = "";
    private string author = "";

    /// <summary>Raised when any field changes, so the wizard checks the question again.</summary>
    public event EventHandler? Changed;

    /// <summary>The short name the limits use to name it.</summary>
    public string Id { get => id; set => Set(ref id, value); }

    public string Title { get => title; set => Set(ref title, value); }

    public string Link { get => link; set => Set(ref link, value); }

    public string Pdf { get => pdf; set => Set(ref pdf, value); }

    public string Version { get => version; set => Set(ref version, value); }

    public string Author { get => author; set => Set(ref author, value); }

    /// <summary>A link or a PDF is given: what a manufacturer philosophy needs.</summary>
    public bool HasDocument => !string.IsNullOrWhiteSpace(Link) || !string.IsNullOrWhiteSpace(Pdf);

    private void Set(ref string field, string value, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (SetField(ref field, value ?? "", name))
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}

/// <summary>The limits of one count: recommended and max, a number or none, and for a manufacturer the quote.</summary>
public sealed class WizardLimit(string measure) : ObservableObject
{
    private string recommended = "";
    private string max = "";
    private string quote = "";
    private string source = "";
    private string page = "";

    public event EventHandler? Changed;

    public string Measure { get; } = measure;

    /// <summary>Empty: not stated; a whole number; or "none": deliberately no limit.</summary>
    public string Recommended { get => recommended; set => Set(ref recommended, value); }

    public string Max { get => max; set => Set(ref max, value); }

    public string Quote { get => quote; set => Set(ref quote, value); }

    /// <summary>The short name of the source the quote is from.</summary>
    public string Source { get => source; set => Set(ref source, value); }

    /// <summary>The page in that source; optional.</summary>
    public string Page { get => page; set => Set(ref page, value); }

    /// <summary>At least one of recommended and max is given, and every given one is a whole number or none.</summary>
    public bool HasNumbers => (Valid(Recommended) || Valid(Max)) && (Recommended.Length == 0 || Valid(Recommended)) && (Max.Length == 0 || Valid(Max));

    private static bool Valid(string value) => value.Trim() == "none" || long.TryParse(value.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out _);

    private void Set(ref string field, string value, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (SetField(ref field, value ?? "", name))
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}

/// <summary>
/// The philosophy wizard (#402, part of #387): the answers to the first five sections, the list of questions with their
/// states, Previous and Next, flags, a progress bar over the required questions, and a draft that is kept on closing.
/// The last sections, the review and saving as a philosophy follow in #403.
/// </summary>
public sealed class PhilosophyWizardViewModel : ObservableObject
{
    /// <summary>The standard counts the wizard offers (base.yaml, #386), in this order.</summary>
    public static readonly IReadOnlyList<string> StandardCounts = ["chain", "tiers", "room"];

    // The counts that add the computer's own hubs: they need section 5.
    private static readonly HashSet<string> WithComputerHubs = ["chain", "tiers"];

    private readonly Dictionary<string, WizardLimit> limits = [];
    private readonly HashSet<string> flagged = [];
    private bool? isManufacturer;
    private bool chain;
    private bool tiers;
    private bool room;
    private bool useMeasured = true;
    private bool useComputer = true;
    private bool useChip = true;
    private string ifUnknown = "at least";
    private WizardQuestion? current;

    public PhilosophyWizardViewModel()
    {
        Sources.CollectionChanged += (_, e) =>
        {
            foreach (var source in e.NewItems?.OfType<WizardSource>() ?? [])
            {
                source.Changed += (_, _) => Check();
            }
            Check();
        };
        NextCommand = new RelayCommand(() => Move(+1));
        PreviousCommand = new RelayCommand(() => Move(-1));
        FlagCommand = new RelayCommand(() =>
        {
            if (Current is { } question && !flagged.Remove(question.Key))
            {
                flagged.Add(question.Key);
            }
            Check();
        });
        NextFlagCommand = new RelayCommand(() => MoveToFlag(+1));
        PreviousFlagCommand = new RelayCommand(() => MoveToFlag(-1));
        AddSourceCommand = new RelayCommand(() => Sources.Add(new WizardSource { Id = $"source{Sources.Count + 1}" }));
        Rebuild();
        Current = Questions[0];
    }

    /// <summary>Every question, by section, in order. Rebuilt when the type or the counts change.</summary>
    public ObservableCollection<WizardQuestion> Questions { get; } = [];

    /// <summary>The question shown on the right; picking a question in the list jumps there.</summary>
    public WizardQuestion? Current
    {
        get => current;
        set
        {
            if (value == null || ReferenceEquals(current, value))
            {
                return;
            }
            current = value;
            foreach (var question in Questions)
            {
                question.IsCurrent = ReferenceEquals(question, value);
            }
            OnPropertyChanged(nameof(Current));
            OnPropertyChanged(nameof(CurrentLimit));
            OnPropertyChanged(nameof(Heading));
            foreach (var shown in new[] { nameof(ShowsType), nameof(ShowsSource), nameof(ShowsCounts), nameof(ShowsLimit), nameof(ShowsHubsUse), nameof(ShowsHubsUnknown) })
            {
                OnPropertyChanged(shown);
            }
        }
    }

    // Which panel the window shows, for the current question.
    public bool ShowsType => Current?.Key == "type";

    public bool ShowsSource => Current?.Key == "source";

    public bool ShowsCounts => Current?.Key == "counts";

    public bool ShowsLimit => CurrentLimit != null;

    public bool ShowsHubsUse => Current?.Key == "hubs.use";

    public bool ShowsHubsUnknown => Current?.Key == "hubs.unknown";

    /// <summary>"Section 4 · Limits", over the question.</summary>
    public string Heading => Current == null ? "" : string.Format(CultureInfo.CurrentCulture, Strings.WizardHeading, Current.Section, SectionName(Current.Section));

    /// <summary>The limits shown when the current question is a count's limit; else null.</summary>
    public WizardLimit? CurrentLimit => Current?.Key.StartsWith("limit:", StringComparison.Ordinal) == true ? limits[Current.Key[6..]] : null;

    /// <summary>Answered required questions out of all required questions, 0 to 100. Optional ones do not slow it.</summary>
    public int Progress { get; private set; }

    /// <summary>"55% of the required questions answered", beside the bar.</summary>
    public string ProgressText => string.Format(CultureInfo.CurrentCulture, Strings.WizardProgress, Progress);

    /// <summary>Every required question is answered.</summary>
    public bool IsComplete => Questions.Where(question => question.IsRequired).All(question => question.IsAnswered);

    public RelayCommand NextCommand { get; }

    public RelayCommand PreviousCommand { get; }

    public RelayCommand FlagCommand { get; }

    public RelayCommand NextFlagCommand { get; }

    public RelayCommand PreviousFlagCommand { get; }

    public RelayCommand AddSourceCommand { get; }

    /// <summary>1. Type: true for a manufacturer philosophy, false for a custom one; null until chosen.</summary>
    public bool? IsManufacturer
    {
        get => isManufacturer;
        set
        {
            if (SetField(ref isManufacturer, value))
            {
                OnPropertyChanged(nameof(IsCustomType));
                OnPropertyChanged(nameof(IsManufacturerType));
                Rebuild();
            }
        }
    }

    /// <summary>The radio button for a custom philosophy.</summary>
    public bool IsCustomType
    {
        get => IsManufacturer == false;
        set
        {
            if (value)
            {
                IsManufacturer = false;
            }
        }
    }

    /// <summary>The radio button for a manufacturer philosophy.</summary>
    public bool IsManufacturerType
    {
        get => IsManufacturer == true;
        set
        {
            if (value)
            {
                IsManufacturer = true;
            }
        }
    }

    /// <summary>2. Source: required for a manufacturer philosophy (a link and/or a PDF), optional for a custom one.</summary>
    public ObservableCollection<WizardSource> Sources { get; } = [];

    /// <summary>3. What you count: chain.</summary>
    public bool Chain { get => chain; set => SetCount(ref chain, value); }

    public bool Tiers { get => tiers; set => SetCount(ref tiers, value); }

    public bool Room { get => room; set => SetCount(ref room, value); }

    /// <summary>The counts chosen, in the order the wizard offers them.</summary>
    public IReadOnlyList<string> Counts =>
        [.. StandardCounts.Where(count => count switch { "chain" => Chain, "tiers" => Tiers, _ => Room })];

    /// <summary>5. The computer's own hubs: accept this computer's measurement.</summary>
    public bool UseMeasured { get => useMeasured; set => SetHubs(ref useMeasured, value); }

    /// <summary>Accept a computer file's value.</summary>
    public bool UseComputer { get => useComputer; set => SetHubs(ref useComputer, value); }

    /// <summary>Accept a chip's value.</summary>
    public bool UseChip { get => useChip; set => SetHubs(ref useChip, value); }

    /// <summary>When unknown: "at least" (the count is a minimum), "measured" or a whole number of hubs to assume.</summary>
    public string IfUnknown
    {
        get => ifUnknown;
        set
        {
            if (SetField(ref ifUnknown, value ?? ""))
            {
                Check();
            }
        }
    }

    /// <summary>The limits of a chosen count; kept when the count is unticked and ticked again.</summary>
    public WizardLimit Limit(string measure)
    {
        if (!limits.TryGetValue(measure, out var limit))
        {
            limit = new WizardLimit(measure);
            limit.Changed += (_, _) => Check();
            limits[measure] = limit;
        }
        return limit;
    }

    private void SetCount(ref bool field, bool value, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (SetField(ref field, value, name))
        {
            Rebuild();
        }
    }

    private void SetHubs(ref bool field, bool value, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (SetField(ref field, value, name))
        {
            Check();
        }
    }

    private static string SectionName(int section) => section switch
    {
        1 => Strings.WizardSectionType,
        2 => Strings.WizardSectionSource,
        3 => Strings.WizardSectionCounts,
        4 => Strings.WizardSectionLimits,
        _ => Strings.WizardSectionHubs,
    };

    // The questions for the answers so far: a limit per chosen count, and the computer's own hubs only when a chosen
    // count adds them. The current question and the flags are kept by key.
    private void Rebuild()
    {
        var keep = Current?.Key;
        Questions.Clear();
        Questions.Add(new WizardQuestion("type", 1, "1", Strings.WizardQuestionType));
        Questions.Add(new WizardQuestion("source", 2, "2", Strings.WizardQuestionSource));
        Questions.Add(new WizardQuestion("counts", 3, "3", Strings.WizardQuestionCounts));
        var counts = Counts;
        for (var i = 0; i < counts.Count; i++)
        {
            Limit(counts[i]);
            Questions.Add(new WizardQuestion($"limit:{counts[i]}", 4, $"4.{i + 1}", string.Format(CultureInfo.CurrentCulture, Strings.WizardQuestionLimit, counts[i])));
        }
        if (counts.Any(WithComputerHubs.Contains))
        {
            Questions.Add(new WizardQuestion("hubs.use", 5, "5.1", Strings.WizardQuestionHubsUse));
            Questions.Add(new WizardQuestion("hubs.unknown", 5, "5.2", Strings.WizardQuestionHubsUnknown));
        }
        current = null;
        Current = Questions.FirstOrDefault(question => question.Key == keep) ?? Questions[0];
        Check();
    }

    // Each question's required and answered state, the flags, and the progress over the required questions.
    private void Check()
    {
        foreach (var question in Questions)
        {
            (question.IsRequired, question.IsAnswered) = question.Key switch
            {
                "type" => (true, IsManufacturer != null),
                "source" => (IsManufacturer == true, Sources.Any(source => source.HasDocument)),
                "counts" => (true, Counts.Count > 0),
                "hubs.use" => (true, UseMeasured || UseComputer || UseChip),
                "hubs.unknown" => (true, IfUnknown is "at least" or "measured" || int.TryParse(IfUnknown, NumberStyles.None, CultureInfo.InvariantCulture, out _)),
                _ => (true, Answered(limits[question.Key[6..]])),
            };
            question.IsFlagged = flagged.Contains(question.Key);
        }
        var required = Questions.Where(question => question.IsRequired).ToList();
        Progress = required.Count == 0 ? 100 : 100 * required.Count(question => question.IsAnswered) / required.Count;
        OnPropertyChanged(nameof(Progress));
        OnPropertyChanged(nameof(ProgressText));
        OnPropertyChanged(nameof(IsComplete));
    }

    // A limit is answered with its numbers; for a manufacturer also with the quote and the source it is from.
    private bool Answered(WizardLimit limit) =>
        limit.HasNumbers && (IsManufacturer != true || (!string.IsNullOrWhiteSpace(limit.Quote) && !string.IsNullOrWhiteSpace(limit.Source)));

    private void Move(int step)
    {
        if (Current != null && Questions.IndexOf(Current) + step is var next && next >= 0 && next < Questions.Count)
        {
            Current = Questions[next];
        }
    }

    // To the next (or previous) flagged question in list order, from the current one; around the end of the list.
    private void MoveToFlag(int step)
    {
        var flags = Questions.Where(question => question.IsFlagged).ToList();
        if (flags.Count == 0 || Current == null)
        {
            return;
        }
        var at = Questions.IndexOf(Current);
        Current = step > 0
            ? flags.FirstOrDefault(question => Questions.IndexOf(question) > at) ?? flags[0]
            : flags.LastOrDefault(question => Questions.IndexOf(question) < at) ?? flags[^1];
    }

    /// <summary>The answers, the flags and the current question, to keep as a draft when the window closes (#387).</summary>
    public string DraftJson() => JsonSerializer.Serialize(new WizardDraft(
        IsManufacturer,
        [.. Sources.Select(source => new WizardDraftSource(source.Id, source.Title, source.Link, source.Pdf, source.Version, source.Author))],
        [.. Counts],
        limits.Values.Select(limit => new WizardDraftLimit(limit.Measure, limit.Recommended, limit.Max, limit.Quote, limit.Source, limit.Page)).ToList(),
        UseMeasured, UseComputer, UseChip, IfUnknown, [.. flagged.Order(StringComparer.Ordinal)], Current?.Key));

    /// <summary>A wizard opened on a draft kept by <see cref="DraftJson"/>; a fresh one when it cannot be read.</summary>
    public static PhilosophyWizardViewModel FromDraft(string? json)
    {
        var wizard = new PhilosophyWizardViewModel();
        WizardDraft? draft;
        try
        {
            draft = json == null ? null : JsonSerializer.Deserialize<WizardDraft>(json);
        }
        catch (JsonException)
        {
            draft = null;
        }
        if (draft == null)
        {
            return wizard;
        }
        wizard.IsManufacturer = draft.IsManufacturer;
        foreach (var source in draft.Sources ?? [])
        {
            if (source == null)
            {
                continue;
            }
            wizard.Sources.Add(new WizardSource { Id = source.Id ?? "", Title = source.Title ?? "", Link = source.Link ?? "", Pdf = source.Pdf ?? "", Version = source.Version ?? "", Author = source.Author ?? "" });
        }
        foreach (var limit in (draft.Limits ?? []).Where(limit => !string.IsNullOrWhiteSpace(limit?.Measure)))
        {
            var answer = wizard.Limit(limit.Measure!.Trim());
            (answer.Recommended, answer.Max, answer.Quote, answer.Source, answer.Page) = (limit.Recommended ?? "", limit.Max ?? "", limit.Quote ?? "", limit.Source ?? "", limit.Page ?? "");
        }
        var counts = draft.Counts ?? [];
        (wizard.Chain, wizard.Tiers, wizard.Room) = (counts.Contains("chain"), counts.Contains("tiers"), counts.Contains("room"));
        (wizard.UseMeasured, wizard.UseComputer, wizard.UseChip, wizard.IfUnknown) = (draft.UseMeasured, draft.UseComputer, draft.UseChip, draft.IfUnknown ?? "at least");
        foreach (var key in (draft.Flags ?? []).OfType<string>())
        {
            wizard.flagged.Add(key);
        }
        wizard.Check();
        wizard.Current = wizard.Questions.FirstOrDefault(question => question.Key == draft.Current) ?? wizard.Questions[0];
        return wizard;
    }

    private sealed record WizardDraft(
        bool? IsManufacturer, List<WizardDraftSource>? Sources, List<string>? Counts, List<WizardDraftLimit>? Limits,
        bool UseMeasured, bool UseComputer, bool UseChip, string? IfUnknown, List<string>? Flags, string? Current);

    private sealed record WizardDraftSource(string? Id, string? Title, string? Link, string? Pdf, string? Version, string? Author);

    private sealed record WizardDraftLimit(string? Measure, string? Recommended, string? Max, string? Quote, string? Source, string? Page);
}
