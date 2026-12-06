using System.Collections.ObjectModel;
using System.Globalization;
using UsbHelper.App.Resources;
using UsbHelper.Core.Database;

namespace UsbHelper.App.ViewModels;

/// <summary>One question of the philosophy wizard (#402), in the list on the left.</summary>
/// <param name="Key">"type", "name", "source", "basis", "counts", "limit:chain", "hubs.use", "hubs.unknown", "cables.length",
/// "special", "cables", "requires", "notes", "signoff" or "review".</param>
public sealed class WizardQuestion(string key, int section, string number, string title) : ObservableObject
{
    private bool isCurrent;
    private bool isFlagged;
    private bool isRequired;
    private bool isAnswered;

    public string Key { get; } = key;

    /// <summary>The section it is in, from 1: Type, Source, What you count, Limits, The computer's own hubs, Special cases,
    /// Cables, Needs a newer app, Notes, Review and save.</summary>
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

    /// <summary>In a conversion of an old custom.yaml (#432): "from your old Custom", "new", or empty.</summary>
    public string Origin { get; set; } = "";

    /// <summary>Why an old value was not carried over as it was (#432); empty when there is nothing to say.</summary>
    public string Note { get; set; } = "";

    /// <summary>Its state in the list (#387): ● current, ⚑ flagged, ✓ done, ! needed but empty; nothing otherwise.</summary>
    public string Mark => IsCurrent ? "●" : IsFlagged ? "⚑" : IsAnswered ? "✓" : IsRequired ? "!" : "";
}

/// <summary>
/// The philosophy wizard (#387): every answer of a philosophy (#402, #403), the list of questions with their states,
/// Previous and Next, flags, a progress bar over the required questions, a draft kept on closing, and the review with
/// the generated file, the load check and the sign-off, then Save as Custom or Export.
/// </summary>
public sealed partial class PhilosophyWizardViewModel : ObservableObject
{
    /// <summary>The standard counts the wizard offers (base.yaml, #386), in this order.</summary>
    public static readonly IReadOnlyList<string> StandardCounts = ["chain", "tiers", "room"];

    private const string ComputerHub = Core.Topology.PathElements.ComputerHub;
    private const string CableLength = Core.Topology.PathElements.CableLength;

    // base.yaml's counts with what each adds up; without a database, chain and tiers add the computer's own hubs.
    private readonly IReadOnlyDictionary<string, IReadOnlyList<string>> standard;
    private readonly HardwareDatabase? database;
    private readonly Dictionary<string, WizardLimit> limits = [];
    private readonly Dictionary<WizardLimit, int> order = [];
    private readonly Dictionary<WizardMeasure, string> ownIds = [];
    private readonly HashSet<string> flagged = [];
    private readonly Dictionary<string, string> origins = [];
    private readonly Dictionary<string, string> conversionNotes = [];
    private List<string> countOrder = [];
    private int nextOrder;
    private bool? isManufacturer;
    private bool proAv;
    private bool own;
    private bool selectable = true;
    private string name = "";
    private string id = "";
    private string link = "";
    private string operatingSystems = "";
    private string basisSource = "";
    private string basisQuote = "";
    private bool chain;
    private bool tiers;
    private bool room;
    private bool useMeasured = true;
    private bool useComputer = true;
    private bool useChip = true;
    private string ifUnknown = "at least";
    private string usb2Metres = "";
    private string usb3Metres = "";
    private string requires = "";
    private string notes = "";
    private string signBy = "";
    private string signRole = "";
    private string signCompany = "";
    private string signDate;
    private string status = "";
    private WizardQuestion? current;

    /// <param name="database">The database the file is checked with (#403); its base.yaml gives the standard counts.</param>
    public PhilosophyWizardViewModel(HardwareDatabase? database = null)
    {
        this.database = database;
        standard = database?.StandardCounts is { Count: > 0 } counts ? counts : new Dictionary<string, IReadOnlyList<string>>
        {
            ["chain"] = [ComputerHub, "hub", "marked_hub"],
            ["tiers"] = ["root_hub", ComputerHub, "hub", "marked_hub", CableLength, "device"],
            ["room"] = ["hub", "marked_hub"],
        };
        signDate = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        Watch(Sources, () => Check());
        // Renaming an own count takes its limit along (#403 review): no answer is lost, and no limit is left per keystroke.
        OwnCounts.CollectionChanged += (_, e) =>
        {
            foreach (var count in e.NewItems?.OfType<WizardMeasure>() ?? [])
            {
                ownIds[count] = count.Id.Trim();
                count.Changed += (_, _) =>
                {
                    if (ownIds[count] is var old && count.Id.Trim() is var now && old != now)
                    {
                        MoveLimit(count, old, now);
                        ownIds[count] = now;
                    }
                    Rebuild();
                };
            }
            Rebuild();
        };
        Watch(SpecialCases, () => Check());
        Watch(CableNotes, () => Check());
        Watch(CableModels, () => Check());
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
        AddOwnCountCommand = new RelayCommand(() => OwnCounts.Add(new WizardMeasure { Id = $"count{OwnCounts.Count + 1}", Elements = "hub, marked_hub" }));
        AddSpecialCommand = new RelayCommand(() => SpecialCases.Add(Ordered(new WizardLimit(Counts.FirstOrDefault() ?? "") { Devices = "camera" })));
        AddCableNoteCommand = new RelayCommand(() => CableNotes.Add(new WizardCableNote { Type = "active_copper" }));
        AddCableModelCommand = new RelayCommand(() => CableModels.Add(new WizardCableModel { Type = "active_optical" }));
        SaveCommand = new RelayCommand(Save, () => CanSave);
        Rebuild();
        Current = Questions[0];
    }

    // A list whose items are watched: an added item's edits call changed, and so does adding or removing one.
    private static void Watch<T>(ObservableCollection<T> items, Action changed) where T : WizardItem
    {
        items.CollectionChanged += (_, e) =>
        {
            foreach (var item in e.NewItems?.OfType<T>() ?? [])
            {
                item.Changed += (_, _) => changed();
            }
            changed();
        };
    }

    private WizardLimit Ordered(WizardLimit limit)
    {
        order[limit] = nextOrder++;
        return limit;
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
            OnPropertyChanged(nameof(CurrentNote));
            OnPropertyChanged(nameof(HasCurrentNote));
            OnPropertyChanged(nameof(CurrentLimit));
            OnPropertyChanged(nameof(Heading));
            foreach (var shown in new[] { nameof(ShowsType), nameof(ShowsName), nameof(ShowsSource), nameof(ShowsBasis), nameof(ShowsCounts), nameof(ShowsLimit),
                nameof(ShowsHubsUse), nameof(ShowsHubsUnknown), nameof(ShowsActiveCables), nameof(ShowsSpecial), nameof(ShowsCables), nameof(ShowsRequires),
                nameof(ShowsNotes), nameof(ShowsSignOff), nameof(ShowsReview) })
            {
                OnPropertyChanged(shown);
            }
            if (value.Key == "review")
            {
                Review();
            }
        }
    }

    /// <summary>The note on the current question from a conversion (#432), shown over its answers.</summary>
    public string CurrentNote => Current?.Note ?? "";

    public bool HasCurrentNote => CurrentNote.Length > 0;

    // Which panel the window shows, for the current question.
    public bool ShowsType => Current?.Key == "type";

    public bool ShowsName => Current?.Key == "name";

    public bool ShowsSource => Current?.Key == "source";

    public bool ShowsBasis => Current?.Key == "basis";

    public bool ShowsCounts => Current?.Key == "counts";

    public bool ShowsLimit => CurrentLimit != null;

    public bool ShowsHubsUse => Current?.Key == "hubs.use";

    public bool ShowsHubsUnknown => Current?.Key == "hubs.unknown";

    public bool ShowsActiveCables => Current?.Key == "cables.length";

    public bool ShowsSpecial => Current?.Key == "special";

    public bool ShowsCables => Current?.Key == "cables";

    public bool ShowsRequires => Current?.Key == "requires";

    public bool ShowsNotes => Current?.Key == "notes";

    public bool ShowsSignOff => Current?.Key == "signoff";

    public bool ShowsReview => Current?.Key == "review";

    /// <summary>"Section 4 · Limits", over the question.</summary>
    public string Heading => Current == null ? "" : string.Format(CultureInfo.CurrentCulture, Strings.WizardHeading, Current.Section, SectionName(Current.Section));

    /// <summary>The limits shown when the current question is a count's limit; else null.</summary>
    public WizardLimit? CurrentLimit => Current?.Key.StartsWith("limit:", StringComparison.Ordinal) == true ? Limit(Current.Key[6..]) : null;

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

    public RelayCommand AddOwnCountCommand { get; }

    public RelayCommand AddSpecialCommand { get; }

    public RelayCommand AddCableNoteCommand { get; }

    public RelayCommand AddCableModelCommand { get; }

    /// <summary>Save as Custom, or Export a manufacturer philosophy (#403); only with no problem left.</summary>
    public RelayCommand SaveCommand { get; }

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
                OnPropertyChanged(nameof(SaveText));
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

    /// <summary>Marked as ProAV in the menu; a manufacturer philosophy always is.</summary>
    public bool ProAv { get => proAv; set => SetChecked(ref proAv, value); }

    /// <summary>1.2 The name in the menu.</summary>
    public string Name { get => name; set => SetText(ref name, value); }

    /// <summary>The short name the file is named after: lower case letters, digits and dashes. Custom is always "custom".</summary>
    public string Id { get => id; set => SetText(ref id, value); }

    /// <summary>The philosophy's own page (#417), optional: an http or https address.</summary>
    public string Link { get => link; set => SetText(ref link, value); }

    /// <summary>What it covers (#418), comma separated: windows, macos or windows/intel; empty for all.</summary>
    public string OperatingSystems
    {
        get => operatingSystems;
        set
        {
            SetText(ref operatingSystems, value);
            if (!writingSystems)
            {
                TickSystems();
            }
        }
    }

    /// <summary>
    /// The operating systems and chips of the database as tick boxes (#418): all ticked covers every one; unticking one
    /// leaves it out. Kept in step with <see cref="OperatingSystems"/>, which is what is saved.
    /// </summary>
    public IReadOnlyList<WizardSystem> Systems => systems ??= [.. (database?.Platforms.Values ?? [])
        .GroupBy(profile => profile.Platform)
        .OrderBy(group => Array.IndexOf<string>(["windows", "macos", "linux", "ubuntu", "debian", "apple-mobile", "android"], group.Key) is var at and >= 0 ? at : int.MaxValue)
        .ThenBy(group => group.Key, StringComparer.Ordinal)
        .Select(group => new WizardSystem(group.Key, group.First().PlatformName is { Length: > 0 } platformName ? platformName : group.Key,
            [.. group.Select(profile => new WizardChip(profile.Chip, profile.ChipName is { Length: > 0 } chipName ? chipName : profile.Chip, WriteSystems))]))];

    private IReadOnlyList<WizardSystem>? systems;
    private bool writingSystems;

    // The ticks as text: empty when all are ticked, else each fully ticked system, and each ticked chip of the others.
    private void WriteSystems()
    {
        var chips = Systems.SelectMany(system => system.Chips).ToList();
        var text = chips.All(chip => chip.IsChecked) ? "" : string.Join(", ", Systems.SelectMany(system =>
            system.Chips.All(chip => chip.IsChecked) ? [system.Platform]
            : system.Chips.Where(chip => chip.IsChecked).Select(chip => $"{system.Platform}/{chip.Chip}")));
        writingSystems = true;
        OperatingSystems = text;
        writingSystems = false;
    }

    // The text as ticks: empty ticks all.
    private void TickSystems()
    {
        var covered = WizardItem.Split(operatingSystems);
        foreach (var system in Systems)
        {
            foreach (var chip in system.Chips)
            {
                chip.Load(covered.Count == 0 || covered.Contains(system.Platform) || covered.Contains($"{system.Platform}/{chip.Chip}"));
            }
        }
    }

    /// <summary>2. Source: required for a manufacturer philosophy (a link and/or a PDF), optional for a custom one.</summary>
    public ObservableCollection<WizardSource> Sources { get; } = [];

    /// <summary>2.2 The words the philosophy is built on: the source's short name.</summary>
    public string BasisSource { get => basisSource; set => SetText(ref basisSource, value); }

    /// <summary>The words, copied exactly.</summary>
    public string BasisQuote { get => basisQuote; set => SetText(ref basisQuote, value); }

    /// <summary>3. What you count: chain.</summary>
    public bool Chain { get => chain; set => SetCount(ref chain, value); }

    public bool Tiers { get => tiers; set => SetCount(ref tiers, value); }

    public bool Room { get => room; set => SetCount(ref room, value); }

    /// <summary>Counts of the philosophy's own (#403), each with the path elements it adds up and their weights.</summary>
    public ObservableCollection<WizardMeasure> OwnCounts { get; } = [];

    /// <summary>The standard counts chosen: in the loaded file's order, the newly ticked after them in the wizard's.</summary>
    public IReadOnlyList<string> Counts =>
        [.. StandardCounts.Where(count => count switch { "chain" => Chain, "tiers" => Tiers, _ => Room })
            .OrderBy(count => countOrder.IndexOf(count) is >= 0 and var at ? at : countOrder.Count + StandardCounts.ToList().IndexOf(count))];

    /// <summary>Every count with a limit: the standard ones chosen, then the own ones.</summary>
    public IReadOnlyList<string> AllCounts => [.. Counts, .. OwnCounts.Select(count => count.Id.Trim()).Where(count => count.Length > 0).Distinct()];

    /// <summary>5. The computer's own hubs: accept this computer's measurement.</summary>
    public bool UseMeasured { get => useMeasured; set => SetChecked(ref useMeasured, value); }

    /// <summary>Accept a computer file's value.</summary>
    public bool UseComputer { get => useComputer; set => SetChecked(ref useComputer, value); }

    /// <summary>Accept a chip's value.</summary>
    public bool UseChip { get => useChip; set => SetChecked(ref useChip, value); }

    /// <summary>When unknown: "at least" (the count is a minimum), "measured" or a whole number of hubs to assume.</summary>
    public string IfUnknown
    {
        get => ifUnknown;
        set
        {
            SetText(ref ifUnknown, value);
            if (WizardItem.Whole(ifUnknown) != null || ifUnknown.Trim() is "measured" or "at least")
            {
                ifUnknownAssume = WizardItem.Whole(ifUnknown) != null;
            }
            OnPropertyChanged(nameof(IfUnknownMeasured));
            OnPropertyChanged(nameof(IfUnknownAtLeast));
            OnPropertyChanged(nameof(IfUnknownAssume));
        }
    }

    /// <summary>The "measured" button of 5.2 (the USB-IF standard's answer).</summary>
    public bool IfUnknownMeasured { get => IfUnknown.Trim() == "measured"; set => Choose(value, "measured"); }

    /// <summary>The "at least" button of 5.2.</summary>
    public bool IfUnknownAtLeast { get => IfUnknown.Trim() == "at least"; set => Choose(value, "at least"); }

    /// <summary>The "assume a number of hubs" button of 5.2; picking it starts at 1.</summary>
    /// <summary>Kept apart from the text, so emptying the number to type a new one keeps this button and the box.</summary>
    public bool IfUnknownAssume
    {
        get => ifUnknownAssume;
        set
        {
            if (value && !ifUnknownAssume)
            {
                ifUnknownAssume = true;
                IfUnknown = "1";
            }
        }
    }

    private bool ifUnknownAssume;

    /// <summary>A new philosophy started from the USB-IF standard (<see cref="FromUsbIf"/>); the limits say so.</summary>
    public bool StartedFromUsbIf { get; private set; }

    private void Choose(bool picked, string answer)
    {
        if (picked)
        {
            IfUnknown = answer;
        }
    }

    /// <summary>5.3 Active cables: an active cable adds a tier per these metres after the first, on USB 2; empty: not stated.</summary>
    public string Usb2Metres { get => usb2Metres; set => SetText(ref usb2Metres, value); }

    public string Usb3Metres { get => usb3Metres; set => SetText(ref usb3Metres, value); }

    /// <summary>6. Special cases: limits for cameras, audio or HID, a bus, or a system or chip.</summary>
    public ObservableCollection<WizardLimit> SpecialCases { get; } = [];

    /// <summary>7. Cables: notes per type and bus; never a status (#372).</summary>
    public ObservableCollection<WizardCableNote> CableNotes { get; } = [];

    /// <summary>Approved cable models.</summary>
    public ObservableCollection<WizardCableModel> CableModels { get; } = [];

    /// <summary>8. What the philosophy needs from the app, one per line; asked only when a loaded file has it.</summary>
    public string Requires { get => requires; set => SetText(ref requires, value); }

    /// <summary>9. Notes: free text; a blank line starts a new note.</summary>
    public string Notes { get => notes; set => SetText(ref notes, value); }

    /// <summary>10.1 Sign-off (#389): who approves this version.</summary>
    public string SignBy { get => signBy; set => SetText(ref signBy, value); }

    public string SignRole { get => signRole; set => SetText(ref signRole, value); }

    public string SignCompany { get => signCompany; set => SetText(ref signCompany, value); }

    /// <summary>YYYY-MM-DD; today by default.</summary>
    public string SignDate { get => signDate; set => SetText(ref signDate, value); }

    /// <summary>10.2 Review: the philosophy in words.</summary>
    public string Summary { get; private set; } = "";

    /// <summary>The generated file, read-only, for "Copy".</summary>
    public string Yaml { get; private set; } = "";

    /// <summary>What stops a save, each going to its question when clicked: the wizard's checks, then the load check.</summary>
    public ObservableCollection<WizardProblem> Problems { get; } = [];

    /// <summary>The flagged questions, by number and title.</summary>
    public string OpenFlags { get; private set; } = "";

    /// <summary>The file name the save writes: custom-&lt;date&gt;.yaml for Custom, &lt;id&gt;-&lt;date&gt;.yaml for a manufacturer.</summary>
    public string? FileName { get; private set; }

    /// <summary>
    /// The project's "Philosophy" form (#487) with this philosophy's name, who signs it off and the app version filled
    /// in; the window puts <see cref="Yaml"/> on the clipboard and opens it. Null while the name is empty.
    /// </summary>
    public Uri? SendUrl => Name.Trim().Length == 0 ? null
        : Submissions.Philosophy(Name, SignCompany.Trim().Length > 0 ? SignCompany : SignBy, AppVersion.Current);

    /// <summary>"Save as Custom" or "Export...".</summary>
    public string SaveText => IsManufacturer == true ? Strings.WizardExport : Strings.WizardSave;

    /// <summary>What the last save did, or why it did not.</summary>
    public string Status { get => status; private set => SetField(ref status, value); }

    private bool CanSave => Problems.Count == 0 && FileName != null;

    /// <summary>
    /// Writes the file (#403): Custom as <c>custom-&lt;date&gt;.yaml</c> next to the settings; a manufacturer philosophy
    /// through Export. Gets the file name and text; returns null when it is written, else why not.
    /// </summary>
    public Func<string, string, string?>? Saver { get; set; }

    /// <summary>The file was saved: the window closes, and the draft is no longer needed.</summary>
    public event EventHandler? Saved;

    private void SetText(ref string field, string value, [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
    {
        if (SetField(ref field, value ?? "", propertyName))
        {
            Check();
        }
    }

    private void SetChecked(ref bool field, bool value, [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
    {
        if (SetField(ref field, value, propertyName))
        {
            Check();
        }
    }

    private void SetCount(ref bool field, bool value, [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
    {
        if (SetField(ref field, value, propertyName))
        {
            Rebuild();
        }
    }

    /// <summary>The count's own limits; kept when the count is unticked and ticked again.</summary>
    public WizardLimit Limit(string measure)
    {
        if (!limits.TryGetValue(measure, out var limit))
        {
            limit = Ordered(new WizardLimit(measure));
            limit.Changed += (_, _) => Check();
            limits[measure] = limit;
        }
        return limit;
    }

    // An own count's limit follows its new name, unless the old name is still another count's or the new one has answers.
    private void MoveLimit(WizardMeasure count, string old, string now)
    {
        if (old.Length == 0 || now.Length == 0 || Counts.Contains(old) || OwnCounts.Any(other => other != count && other.Id.Trim() == old)
            || !limits.TryGetValue(old, out var limit) || (limits.TryGetValue(now, out var there) && !there.IsEmpty))
        {
            return;
        }
        limits.Remove(old);
        limits[now] = limit;
        limit.Measure = now;
    }

    // The evidence of the counts as chosen: what adds the computer's own hubs, and what converts a cable's length.
    private IEnumerable<IReadOnlyList<string>> ChosenElements() =>
        [.. Counts.Select(count => standard.GetValueOrDefault(count) ?? []), .. OwnCounts.Select(count => WizardItem.Split(count.Elements))];

    private static string SectionName(int section) => section switch
    {
        1 => Strings.WizardSectionType,
        2 => Strings.WizardSectionSource,
        3 => Strings.WizardSectionCounts,
        4 => Strings.WizardSectionLimits,
        5 => Strings.WizardSectionHubs,
        6 => Strings.WizardSectionSpecial,
        7 => Strings.WizardSectionCables,
        8 => Strings.WizardSectionRequires,
        9 => Strings.WizardSectionNotes,
        _ => Strings.WizardSectionReview,
    };

    // The questions for the answers so far: a limit per chosen count, the computer's own hubs only when a chosen count
    // adds them, active cables only when one converts a cable's length. The current question and the flags are kept by key.
    private void Rebuild()
    {
        var keep = Current?.Key;
        Questions.Clear();
        Questions.Add(new WizardQuestion("type", 1, "1.1", Strings.WizardQuestionType));
        Questions.Add(new WizardQuestion("name", 1, "1.2", Strings.WizardQuestionName));
        Questions.Add(new WizardQuestion("source", 2, "2.1", Strings.WizardQuestionSource));
        Questions.Add(new WizardQuestion("basis", 2, "2.2", Strings.WizardQuestionBasis));
        Questions.Add(new WizardQuestion("counts", 3, "3", Strings.WizardQuestionCounts));
        var counts = AllCounts;
        for (var i = 0; i < counts.Count; i++)
        {
            Limit(counts[i]);
            Questions.Add(new WizardQuestion($"limit:{counts[i]}", 4, $"4.{i + 1}", string.Format(CultureInfo.CurrentCulture, Strings.WizardQuestionLimit, counts[i])));
        }
        var elements = ChosenElements().ToList();
        var five = 0;
        if (elements.Any(each => each.Contains(ComputerHub)))
        {
            Questions.Add(new WizardQuestion("hubs.use", 5, $"5.{++five}", Strings.WizardQuestionHubsUse));
            Questions.Add(new WizardQuestion("hubs.unknown", 5, $"5.{++five}", Strings.WizardQuestionHubsUnknown));
        }
        if (elements.Any(each => each.Contains(CableLength)))
        {
            Questions.Add(new WizardQuestion("cables.length", 5, $"5.{++five}", Strings.WizardQuestionActiveCables));
        }
        Questions.Add(new WizardQuestion("special", 6, "6", Strings.WizardQuestionSpecial));
        Questions.Add(new WizardQuestion("cables", 7, "7", Strings.WizardQuestionCables));
        if (Requires.Trim().Length > 0)
        {
            Questions.Add(new WizardQuestion("requires", 8, "8", Strings.WizardQuestionRequires));
        }
        Questions.Add(new WizardQuestion("notes", 9, "9", Strings.WizardQuestionNotes));
        Questions.Add(new WizardQuestion("signoff", 10, "10.1", Strings.WizardQuestionSignOff));
        Questions.Add(new WizardQuestion("review", 10, "10.2", Strings.WizardQuestionReview));
        foreach (var question in Questions)
        {
            question.Origin = origins.GetValueOrDefault(question.Key) ?? (origins.Count > 0 ? Strings.WizardNewQuestion : "");
            question.Note = conversionNotes.GetValueOrDefault(question.Key) ?? "";
        }
        OnPropertyChanged(nameof(AllCounts));
        current = null;
        Current = Questions.FirstOrDefault(question => question.Key == keep) ?? Questions[0];
        Check();
    }

    // Each question's required and answered state, the flags, and the progress over the required questions.
    private void Check()
    {
        var manufacturer = IsManufacturer == true;
        foreach (var question in Questions)
        {
            (question.IsRequired, question.IsAnswered) = question.Key switch
            {
                "type" => (true, IsManufacturer != null),
                "name" => (true, Name.Trim().Length > 0 && (!manufacturer || IdPattern().IsMatch(Id.Trim()))),
                "source" => (manufacturer, Sources.Any(source => source.HasDocument)),
                "basis" => (manufacturer, BasisSource.Trim().Length > 0 && BasisQuote.Trim().Length > 0),
                "counts" => (true, AllCounts.Count > 0),
                "hubs.use" => (true, UseMeasured || UseComputer || UseChip),
                "hubs.unknown" => (true, IfUnknown.Trim() is "at least" or "measured" || WizardItem.Whole(IfUnknown) != null),
                "cables.length" => (false, Usb2Metres.Trim().Length + Usb3Metres.Trim().Length > 0 && WizardItem.EmptyOrWhole(Usb2Metres) && WizardItem.EmptyOrWhole(Usb3Metres)),
                "special" => (false, SpecialCases.Count > 0 && SpecialCases.All(Answered)),
                "cables" => (false, CableNotes.Count + CableModels.Count > 0),
                "requires" => (false, Requires.Trim().Length > 0),
                "notes" => (false, Notes.Trim().Length > 0),
                "signoff" => (true, SignBy.Trim().Length > 0 && Date(SignDate) != null),
                "review" => (false, Problems.Count == 0 && Yaml.Length > 0),
                // A count's limit: its own numbers, or only special cases for it.
                _ => (true, Answered(Limit(question.Key[6..])) || (Limit(question.Key[6..]).IsEmpty && SpecialCases.Any(each => each.Measure.Trim() == question.Key[6..] && Answered(each)))),
            };
            question.IsFlagged = flagged.Contains(question.Key);
        }
        var required = Questions.Where(question => question.IsRequired).ToList();
        Progress = required.Count == 0 ? 100 : 100 * required.Count(question => question.IsAnswered) / required.Count;
        OnPropertyChanged(nameof(Progress));
        OnPropertyChanged(nameof(ProgressText));
        OnPropertyChanged(nameof(IsComplete));
        if (Current?.Key == "review")
        {
            Review();
        }
    }

    // A limit is answered with its numbers; for a manufacturer also with the quote and the source it is from.
    private bool Answered(WizardLimit limit) =>
        limit.HasNumbers && (IsManufacturer != true || (!string.IsNullOrWhiteSpace(limit.Quote) && !string.IsNullOrWhiteSpace(limit.Source)));

    private static DateOnly? Date(string text) =>
        DateOnly.TryParseExact(text.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    [System.Text.RegularExpressions.GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial System.Text.RegularExpressions.Regex IdPattern();

    private void Move(int step)
    {
        if (Current != null && Questions.IndexOf(Current) + step is var next && next >= 0 && next < Questions.Count)
        {
            Current = Questions[next];
        }
    }

    /// <summary>Goes to the question with this key, if it is in the list.</summary>
    public void GoTo(string key)
    {
        if (Questions.FirstOrDefault(question => question.Key == key) is { } question)
        {
            Current = question;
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
}
