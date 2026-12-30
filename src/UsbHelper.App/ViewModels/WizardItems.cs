using System.Globalization;
using UsbHelper.Core.Database;

namespace UsbHelper.App.ViewModels;

/// <summary>An answer of the philosophy wizard made of several text fields; raises <see cref="Changed"/> on any edit.</summary>
public abstract class WizardItem : ObservableObject
{
    /// <summary>Raised when any field changes, so the wizard checks its question again.</summary>
    public event EventHandler? Changed;

    protected void Set(ref string field, string value, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (SetField(ref field, value ?? "", name))
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    protected void Set(ref bool field, bool value, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (SetField(ref field, value, name))
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>"a, b" as ["a", "b"]: the items of a comma-separated field, trimmed, without empty ones.</summary>
    public static IReadOnlyList<string> Split(string text) =>
        [.. text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)];

    /// <summary>A whole number of 0 or more, or null when <paramref name="text"/> is empty or not one.</summary>
    public static long? Whole(string text) =>
        long.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : null;

    /// <summary>Empty, or a whole number of 0 or more.</summary>
    public static bool EmptyOrWhole(string text) => text.Trim().Length == 0 || Whole(text) != null;
}

/// <summary>A source of the philosophy (#333): a web page and/or a PDF, with what it is.</summary>
public sealed class WizardSource : WizardItem
{
    private string id = "";
    private string title = "";
    private string link = "";
    private string pdf = "";
    private string version = "";
    private string author = "";
    private string read = "";

    /// <summary>The source as it was loaded, whose other entries and quotes are kept (#403); null for a new one.</summary>
    public GuideSource? Original { get; init; }

    /// <summary>The short name the limits use to name it.</summary>
    public string Id { get => id; set => Set(ref id, value); }

    public string Title { get => title; set => Set(ref title, value); }

    public string Link { get => link; set => Set(ref link, value); }

    public string Pdf { get => pdf; set => Set(ref pdf, value); }

    public string Version { get => version; set => Set(ref version, value); }

    public string Author { get => author; set => Set(ref author, value); }

    /// <summary>How it was read, for example "the copy quoted in #325".</summary>
    public string Read { get => read; set => Set(ref read, value); }

    /// <summary>A link or a PDF is given as a web address: what a manufacturer philosophy needs.</summary>
    public bool HasDocument => Url(Link) != null || Url(Pdf) != null;

    /// <summary>The link or PDF as typed, when it is given but is not an http or https address.</summary>
    public IEnumerable<string> NotAddresses => new[] { Link, Pdf }.Where(text => text.Trim().Length > 0 && Url(text) == null).Select(text => text.Trim());

    /// <summary>A loaded source's answers: its link, its first PDF and what it is.</summary>
    public static WizardSource From(GuideSource source) => new()
    {
        Original = source,
        Id = source.Id,
        Title = source.Title ?? "",
        Link = source.Link ?? "",
        Pdf = FirstPdf(source)?.Url?.ToString() ?? "",
        Version = source.Version ?? "",
        Author = source.Author ?? "",
        Read = source.Read ?? "",
    };

    private static SourceFile? FirstPdf(GuideSource source) => source.Files.FirstOrDefault(file => file.IsPdf);

    /// <summary>
    /// As a source of the file. A loaded source keeps its entries and quotes. A changed link or PDF replaces the entry it
    /// was, in its place and under its name, so the quotes that name it still find it; the other entries are kept.
    /// </summary>
    public GuideSource ToSource()
    {
        var files = Original?.Files.ToList() ?? [];
        var quoted = Original?.Quotes.Select(quote => quote.File).ToHashSet() ?? [];
        var original = Original == null ? null : From(Original);
        void Replace(int at, string text, bool isPdf)
        {
            if (Url(text) is not { } url)
            {
                if (at >= 0)
                {
                    files.RemoveAt(at);
                }
                return;
            }
            // A new PDF is the first entry; a link with no entry of its own is the source's 'link' field, beside its PDFs.
            if (at < 0)
            {
                if (isPdf)
                {
                    files.Insert(0, PhilosophyDraft.FileFor(url, isPdf));
                }
                return;
            }
            // A name the reader made from the old address follows the new one, unless a quote names it.
            var old = files[at];
            var name = old.Url != null && old.Name == PhilosophyDraft.FileFor(old.Url, isPdf).Name && !quoted.Contains(old.Name)
                ? PhilosophyDraft.FileFor(url, isPdf).Name : old.Name;
            files[at] = old with { Url = url, Name = name, Sha256 = null, Size = null };
        }
        if (original?.Pdf != Pdf.Trim())
        {
            Replace(files.FindIndex(file => file.IsPdf), Pdf, isPdf: true);
        }
        if (original?.Link != Link.Trim())
        {
            Replace(files.FindIndex(file => !file.IsPdf && original != null && file.Url?.ToString() == original.Link), Link, isPdf: false);
        }
        // Only a link: the reader makes the one entry from it, as before #333.
        if (files.Count == 0 && Url(Link) is { } only)
        {
            files.Add(PhilosophyDraft.FileFor(only, isPdf: false));
        }
        return new GuideSource(Id.Trim(), Text(Link), Text(Title), Text(Author), Text(Version), Text(Read))
        {
            Files = files,
            Quotes = Original?.Quotes ?? [],
        };
    }

    private static Uri? Url(string text) =>
        Uri.TryCreate(text.Trim(), UriKind.Absolute, out var url) && url.Scheme is "http" or "https" ? url : null;

    internal static string? Text(string text) => text.Trim().Length == 0 ? null : text.Trim();
}

/// <summary>
/// One limit (#387): a count's own numbers, or a special case of it (#403) for a bus, device kinds or systems; each with
/// recommended and max, a whole number or none, and for a manufacturer the quote and its source.
/// </summary>
public sealed class WizardLimit(string measure) : WizardItem
{
    private string measure = measure;
    private string bus = "";
    private string devices = "";
    private string on = "";
    private string recommended = "";
    private string max = "";
    private string quote = "";
    private string source = "";

    /// <summary>The count it limits.</summary>
    public string Measure { get => measure; set => Set(ref measure, value); }

    /// <summary>usb2 or usb3; empty for both.</summary>
    public string Bus { get => bus; set => Set(ref bus, value); }

    /// <summary>The device kinds it is for, comma separated: camera, audio, hid; empty for every device.</summary>
    public string Devices { get => devices; set => Set(ref devices, value); }

    /// <summary>The systems it is for, comma separated: windows or macos/apple; empty for every system.</summary>
    public string On { get => on; set => Set(ref on, value); }

    /// <summary>Empty: not stated; a whole number; or "none": deliberately no limit.</summary>
    public string Recommended { get => recommended; set => Set(ref recommended, value); }

    public string Max { get => max; set => Set(ref max, value); }

    public string Quote { get => quote; set => Set(ref quote, value); }

    /// <summary>The short name of the source the quote is from.</summary>
    public string Source { get => source; set => Set(ref source, value); }

    /// <summary>The device kinds offered for this case; set once, so a choice never changes the list under the drop-down.</summary>
    public IReadOnlyList<WizardChoice> DeviceChoices { get; private set; } = WizardChoices.Devices;

    /// <summary>Takes the device kinds of a loaded file or draft, keeping HID selectable where it already stands.</summary>
    public void Load(string kinds)
    {
        DeviceChoices = kinds.Trim() == "hid" ? WizardChoices.DevicesWithHid : WizardChoices.Devices;
        Devices = kinds;
    }

    /// <summary>The count's own numbers: no bus, device kinds or systems.</summary>
    public bool IsPlain => Bus.Trim().Length == 0 && Devices.Trim().Length == 0 && On.Trim().Length == 0;

    /// <summary>Anything is filled in.</summary>
    public bool IsEmpty => new[] { Recommended, Max, Quote, Source }.All(text => text.Trim().Length == 0);

    /// <summary>At least one of recommended and max is given, and every given one is a whole number or none.</summary>
    public bool HasNumbers => (Valid(Recommended) || Valid(Max)) && (Recommended.Trim().Length == 0 || Valid(Recommended)) && (Max.Trim().Length == 0 || Valid(Max));

    private static bool Valid(string value) => value.Trim() == "none" || Whole(value) != null;

    /// <summary>A loaded rule's answers.</summary>
    public static WizardLimit From(GuideRule rule)
    {
        var limit = new WizardLimit(rule.Measure)
        {
            Bus = rule.Bus ?? "",
            On = string.Join(", ", rule.On),
            Recommended = rule.RecommendedNone ? "none" : rule.Recommended?.ToString(CultureInfo.InvariantCulture) ?? "",
            Max = rule.MaxNone ? "none" : rule.Max?.ToString(CultureInfo.InvariantCulture) ?? "",
            Quote = rule.Quote ?? "",
            Source = rule.Source ?? "",
        };
        limit.Load(string.Join(", ", rule.Devices));
        return limit;
    }

    /// <summary>As a rule of the file; a number that is not one is left out, and the review says so.</summary>
    public GuideRule ToRule() => new(Measure.Trim(), WizardSource.Text(Bus), Split(Devices), Split(On),
        Whole(Recommended), Whole(Max), Recommended.Trim() == "none", Max.Trim() == "none",
        WizardSource.Text(Source), WizardSource.Text(Quote), "", 0);
}

/// <summary>A count of the philosophy's own (#403): the path elements it adds up, and how much each counts.</summary>
public sealed class WizardMeasure : WizardItem
{
    private string id = "";
    private string elements = "";
    private string weights = "";
    private string hubsFrom = "";
    private string ifUnknown = "";
    private string usb2Metres = "";
    private string usb3Metres = "";

    /// <summary>The path elements a count can add up (<see cref="Core.Topology.PathElements"/>).</summary>
    public static readonly IReadOnlyList<string> Known =
        ["root_hub", "computer_hub", "hub", "marked_hub", "cable_length", "usb4_router", "device"];

    public string Id { get => id; set => Set(ref id, value); }

    /// <summary>Comma separated, for example "computer_hub, hub, marked_hub".</summary>
    public string Elements { get => elements; set => Set(ref elements, value); }

    /// <summary>Comma separated element=whole number, for example "marked_hub=2"; 1 when not listed.</summary>
    public string Weights { get => weights; set => Set(ref weights, value); }

    /// <summary>
    /// This count's own evidence for the computer's hubs, comma separated: measured, computer, chip. Empty: as the answer
    /// in section 5, which every count shares unless it says otherwise (#403).
    /// </summary>
    public string HubsFrom { get => hubsFrom; set => Set(ref hubsFrom, value); }

    /// <summary>This count's own "when unknown"; empty: as section 5.</summary>
    public string IfUnknown { get => ifUnknown; set => Set(ref ifUnknown, value); }

    /// <summary>This count's own metres per tier on USB 2; empty: as section 5.</summary>
    public string Usb2Metres { get => usb2Metres; set => Set(ref usb2Metres, value); }

    public string Usb3Metres { get => usb3Metres; set => Set(ref usb3Metres, value); }

    /// <summary>The weights, or null when one is not element=whole number.</summary>
    public IReadOnlyDictionary<string, int>? WeightMap
    {
        get
        {
            var map = new Dictionary<string, int>();
            foreach (var pair in Split(Weights))
            {
                var parts = pair.Split('=', StringSplitOptions.TrimEntries);
                if (parts.Length != 2 || parts[0].Length == 0 || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var weight))
                {
                    return null;
                }
                map[parts[0]] = weight;
            }
            return map;
        }
    }

    public static WizardMeasure From(GuideMeasure measure) => new()
    {
        Id = measure.Id,
        Elements = string.Join(", ", measure.Counts),
        Weights = string.Join(", ", measure.Weights.Select(each => $"{each.Key}={each.Value.ToString(CultureInfo.InvariantCulture)}")),
    };
}

/// <summary>A note on cables of a type (#372); a note only, never a status.</summary>
public sealed class WizardCableNote : WizardItem
{
    private string type = "";
    private string bus = "";
    private string text = "";
    private string source = "";
    private string quote = "";

    /// <summary>passive, active_copper, active_optical or usb4 (<see cref="Core.Topology.CableMark.Kinds"/>).</summary>
    public string Type { get => type; set => Set(ref type, value); }

    public string Bus { get => bus; set => Set(ref bus, value); }

    public string Text { get => text; set => Set(ref text, value); }

    public string Source { get => source; set => Set(ref source, value); }

    public string Quote { get => quote; set => Set(ref quote, value); }

    public static WizardCableNote From(CableNote note) => new()
    {
        Type = note.Type,
        Bus = note.Bus ?? "",
        Text = note.Text,
        Source = note.Source ?? "",
        Quote = note.Quote ?? "",
    };

    public CableNote ToNote() => new(Type.Trim(), WizardSource.Text(Bus), Text.Trim(), WizardSource.Text(Source), WizardSource.Text(Quote));
}

/// <summary>A cable model the philosophy approves (#372), with what its maker states.</summary>
public sealed class WizardCableModel : WizardItem
{
    private string name = "";
    private string type = "";
    private string length = "";
    private string bus = "";
    private string speed = "";
    private string hubs = "";
    private string tiers = "";
    private bool host = true;
    private string note = "";
    private string source = "";

    public string Name { get => name; set => Set(ref name, value); }

    public string Type { get => type; set => Set(ref type, value); }

    /// <summary>Whole metres.</summary>
    public string Length { get => length; set => Set(ref length, value); }

    public string Bus { get => bus; set => Set(ref bus, value); }

    public string Speed { get => speed; set => Set(ref speed, value); }

    public string Hubs { get => hubs; set => Set(ref hubs, value); }

    public string Tiers { get => tiers; set => Set(ref tiers, value); }

    /// <summary>It can be the cable from the computer.</summary>
    public bool Host { get => host; set => Set(ref host, value); }

    public string Note { get => note; set => Set(ref note, value); }

    public string Source { get => source; set => Set(ref source, value); }

    public static WizardCableModel From(CableModel model) => new()
    {
        Name = model.Name,
        Type = model.Type,
        Length = model.Length.ToString("0.###", CultureInfo.InvariantCulture),
        Bus = model.Bus switch { Core.Detection.UsbBus.Usb2 => "usb2", Core.Detection.UsbBus.Usb3 => "usb3", _ => "" },
        Speed = model.Speed ?? "",
        Hubs = model.Hubs?.ToString(CultureInfo.InvariantCulture) ?? "",
        Tiers = model.Tiers?.ToString(CultureInfo.InvariantCulture) ?? "",
        Host = model.HostAllowed,
        Note = model.Note ?? "",
        Source = model.Source ?? "",
    };

    public CableModel ToModel() =>
        new(Name.Trim(), Type.Trim(), double.TryParse(Length.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var metres) ? metres : 0,
            WizardSource.Text(Speed), (int?)Whole(Hubs), (int?)Whole(Tiers), Host, WizardSource.Text(Note), WizardSource.Text(Source))
        {
            Bus = Bus.Trim() switch { "usb2" => Core.Detection.UsbBus.Usb2, "usb3" => Core.Detection.UsbBus.Usb3, _ => null },
        };
}

/// <summary>A problem the review shows (#403), with the question it belongs to; clicking it goes there.</summary>
public sealed record WizardProblem(string Question, string Text, RelayCommand Go);

/// <summary>A chip in the wizard's operating systems (#418): ticked when the philosophy covers it.</summary>
public sealed class WizardChip(string chip, string name, Action changed) : ObservableObject
{
    private bool isChecked = true;

    public string Chip { get; } = chip;

    public string Name { get; } = name;

    public bool IsChecked
    {
        get => isChecked;
        set
        {
            if (SetField(ref isChecked, value))
            {
                changed();
            }
        }
    }

    /// <summary>Sets the tick without telling the wizard, for reading what is typed or loaded.</summary>
    internal void Load(bool value) => SetField(ref isChecked, value, nameof(IsChecked));
}

/// <summary>An operating system in the wizard (#418), with a tick per chip; its name ticks or unticks them all.</summary>
public sealed class WizardSystem(string platform, string name, IReadOnlyList<WizardChip> chips)
{
    public string Platform { get; } = platform;

    public string Name { get; } = name;

    public IReadOnlyList<WizardChip> Chips { get; } = chips;

    public RelayCommand ToggleAll => field ??= new RelayCommand(() =>
    {
        var tick = !Chips.All(chip => chip.IsChecked);
        foreach (var chip in Chips)
        {
            chip.IsChecked = tick;
        }
    });
}
