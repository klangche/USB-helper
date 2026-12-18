using System.Collections.ObjectModel;
using System.Globalization;

namespace UsbHelper.App.ViewModels;

/// <summary>
/// The Computers menu as groups (owner 2026-12-18): always by brand, spelled one way whatever the case ("ASUS", "Asus",
/// "ASUSTeK" are one), by chip inside a brand once it has <see cref="ChipSplitFrom"/> computers or more. A search box
/// takes several terms and shows what matches any of them, so "ASUS Apple M1 AMD" lists all four. A box per brand ticks
/// every computer shown in it.
/// </summary>
public sealed class ComputerPicker : ObservableObject
{
    /// <summary>A brand with this many computers or more is split by chip.</summary>
    public const int ChipSplitFrom = 12;

    /// <summary>Few computers, so every brand starts open; more, and only brands with a ticked computer do.</summary>
    private const int OpenAllUpTo = 15;

    private static readonly Dictionary<string, string> Brands = new(StringComparer.OrdinalIgnoreCase)
    {
        ["asus"] = "ASUS",
        ["asustek"] = "ASUS",
        ["apple"] = "Apple",
        ["macbook"] = "Apple",
        ["mac"] = "Apple",
        ["imac"] = "Apple",
        ["hp"] = "HP",
        ["hewlett-packard"] = "HP",
        ["hewlett"] = "HP",
        ["dell"] = "Dell",
        ["lenovo"] = "Lenovo",
        ["microsoft"] = "Microsoft",
        ["samsung"] = "Samsung",
        ["acer"] = "Acer",
        ["msi"] = "MSI",
        ["micro-star"] = "MSI",
        ["lg"] = "LG",
        ["razer"] = "Razer",
        ["gigabyte"] = "Gigabyte",
        ["huawei"] = "Huawei",
        ["framework"] = "Framework",
        ["windows"] = "Generic",
        ["generic"] = "Generic",
    };

    private readonly IReadOnlyList<ProfileOption> options;
    private readonly Action<Action> batch;
    private readonly Dictionary<string, bool> opened = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<ComputerGroup> all;
    private string search = "";

    public ComputerPicker(IReadOnlyList<ProfileOption> computers, Action<Action> batch)
    {
        options = computers;
        this.batch = batch;
        all = [.. computers.GroupBy(option => BrandOf(option), StringComparer.OrdinalIgnoreCase)
            .OrderBy(group => group.Key == "Generic" ? 1 : 0).ThenBy(group => group.Key, StringComparer.CurrentCultureIgnoreCase)
            .Select(group => new ComputerGroup(NiceName(group.Key, group.Select(BrandSpelling)), [.. group], batch))];
        foreach (var option in computers)
        {
            option.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(ProfileOption.IsChecked))
                {
                    RefreshSelected();
                }
            };
        }
        Rebuild();
        RefreshSelected();
    }

    /// <summary>The groups that have something to show for the search; every group when it is empty.</summary>
    public ObservableCollection<ComputerGroup> Groups { get; } = [];

    /// <summary>The ticked computers, as chips on top: a ticked one never hides inside a closed brand.</summary>
    public ObservableCollection<ProfileOption> Selected { get; } = [];

    public bool HasSelected => Selected.Count > 0;

    public string SelectedText => string.Format(CultureInfo.CurrentCulture, Resources.Strings.ComputersSelected, Selected.Count);

    public string SearchPrompt => string.Format(CultureInfo.CurrentCulture, Resources.Strings.ComputersSearch, options.Count);

    public bool NothingFound => Groups.Count == 0;

    public string Search
    {
        get => search;
        set
        {
            if (SetField(ref search, value ?? ""))
            {
                Rebuild();
            }
        }
    }

    public RelayCommand ClearAll => field ??= new RelayCommand(() => batch(() =>
    {
        foreach (var option in options)
        {
            option.IsChecked = false;
        }
    }));

    private void RefreshSelected()
    {
        Selected.Clear();
        foreach (var option in options.Where(option => option.IsChecked))
        {
            Selected.Add(option);
        }
        OnPropertyChanged(nameof(HasSelected));
        OnPropertyChanged(nameof(SelectedText));
    }

    private void Rebuild()
    {
        foreach (var group in Groups)
        {
            opened[group.Name] = group.IsExpanded;
        }
        var terms = Terms(search);
        var searching = terms.Count > 0;
        Groups.Clear();
        foreach (var group in all)
        {
            var shown = searching ? group.All.Where(option => Matches(option, terms)).ToList() : group.All;
            if (shown.Count == 0)
            {
                continue;
            }
            group.Show(shown, searching ? true
                : opened.TryGetValue(group.Name, out var was) ? was
                : options.Count <= OpenAllUpTo || group.All.Any(option => option.IsChecked));
            Groups.Add(group);
        }
        OnPropertyChanged(nameof(NothingFound));
    }

    /// <summary>The search words: split at spaces, a "quoted phrase" kept whole, AND, OR, + and , dropped. A computer matches when it has any of them.</summary>
    public static IReadOnlyList<string> Terms(string text)
    {
        var terms = new List<string>();
        var word = new System.Text.StringBuilder();
        var quoted = false;
        void End()
        {
            if (word.Length > 0)
            {
                terms.Add(word.ToString());
                word.Clear();
            }
        }
        foreach (var c in text)
        {
            if (c == '"')
            {
                quoted = !quoted;
                if (!quoted)
                {
                    End();
                }
            }
            else if (!quoted && (char.IsWhiteSpace(c) || c is ',' or '+' or '&'))
            {
                End();
            }
            else
            {
                word.Append(c);
            }
        }
        End();
        return [.. terms.Where(term => !term.Equals("AND", StringComparison.OrdinalIgnoreCase) && !term.Equals("OR", StringComparison.OrdinalIgnoreCase))];
    }

    /// <summary>True when any term is in the computer's name, brand, chip or operating system, whatever the case.</summary>
    public static bool Matches(ProfileOption option, IReadOnlyList<string> terms)
    {
        var text = $"{option.Label} {BrandOf(option)} {option.Profile.Find("manufacturer")?.Scalar} {option.Profile.ChipName} {option.Profile.PlatformName}";
        return terms.Any(term => text.Contains(term, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The brand a computer is listed under; "ASUSTeK COMPUTER INC." and "Asus" give the same one.</summary>
    public static string BrandOf(ProfileOption option)
    {
        var first = FirstWord(option.Profile.Find("manufacturer")?.Scalar as string ?? option.Label);
        return Brands.TryGetValue(first, out var brand) ? brand : first.Length == 0 ? "Generic" : first;
    }

    private static string BrandSpelling(ProfileOption option) => FirstWord(option.Profile.Find("manufacturer")?.Scalar as string ?? option.Label);

    private static string FirstWord(string text) =>
        text.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim(',', '.', '(', ')') ?? "";

    // A brand not in the list: the spelling with mixed case if there is one, else the first; all lower case gets a capital.
    private static string NiceName(string key, IEnumerable<string> spellings)
    {
        if (Brands.TryGetValue(key, out var known))
        {
            return known;
        }
        var spelling = spellings.FirstOrDefault(each => each.Any(char.IsUpper) && each.Any(char.IsLower)) ?? spellings.First();
        return spelling.All(c => !char.IsLetter(c) || char.IsLower(c)) ? char.ToUpperInvariant(spelling[0]) + spelling[1..] : spelling;
    }
}

/// <summary>One brand in the Computers menu: a tick-all box, a count, and the computers, in sections by chip when there are many.</summary>
public sealed class ComputerGroup : ObservableObject
{
    private readonly Action<Action> batch;
    private IReadOnlyList<ProfileOption> shown;
    private bool isExpanded;

    public ComputerGroup(string name, IReadOnlyList<ProfileOption> items, Action<Action> batch)
    {
        Name = name;
        All = items;
        shown = items;
        this.batch = batch;
        foreach (var item in items)
        {
            item.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(ProfileOption.IsChecked))
                {
                    OnPropertyChanged(nameof(State));
                    OnPropertyChanged(nameof(Mark));
                    OnPropertyChanged(nameof(CountText));
                }
            };
        }
        Show(items, false);
    }

    public string Name { get; }

    public IReadOnlyList<ProfileOption> All { get; }

    /// <summary>The computers shown (all, or the ones the search found), in sections: titled by chip for a big brand, one untitled section otherwise.</summary>
    public IReadOnlyList<ComputerSection> Sections { get; private set; } = [];

    public bool IsExpanded
    {
        get => isExpanded;
        set => SetField(ref isExpanded, value);
    }

    /// <summary>Every computer shown is ticked (true), none (false) or some (null).</summary>
    public bool? State => shown.All(item => item.IsChecked) ? true : shown.Any(item => item.IsChecked) ? null : false;

    /// <summary>The box: a tick, a dash for some, nothing for none.</summary>
    public string Mark => State switch { true => "✓", null => "–", _ => "" };

    public string CountText => string.Format(CultureInfo.CurrentCulture, Resources.Strings.ComputersCount, shown.Count(item => item.IsChecked), shown.Count);

    /// <summary>Ticks every computer shown, or unticks them all when every one is ticked; one check of the setup for all.</summary>
    public RelayCommand ToggleAll => field ??= new RelayCommand(() =>
    {
        var tick = State != true;
        batch(() =>
        {
            foreach (var item in shown)
            {
                item.IsChecked = tick;
            }
        });
    });

    public void Show(IReadOnlyList<ProfileOption> items, bool expanded)
    {
        shown = items;
        IsExpanded = expanded;
        Sections = items.Count >= ComputerPicker.ChipSplitFrom
            ? [.. items.GroupBy(item => item.Profile.ChipName is { Length: > 0 } chip ? chip : item.Profile.PlatformName, StringComparer.CurrentCultureIgnoreCase)
                .OrderBy(group => group.Key, StringComparer.CurrentCultureIgnoreCase).Select(group => new ComputerSection(group.Key, [.. group]))]
            : [new ComputerSection("", items)];
        OnPropertyChanged(nameof(Sections));
        OnPropertyChanged(nameof(State));
        OnPropertyChanged(nameof(Mark));
        OnPropertyChanged(nameof(CountText));
    }
}

/// <summary>A run of computers in a brand, titled by chip when the brand is split; the title is empty otherwise.</summary>
public sealed record ComputerSection(string Title, IReadOnlyList<ProfileOption> Items)
{
    public bool HasTitle => Title.Length > 0;
}
