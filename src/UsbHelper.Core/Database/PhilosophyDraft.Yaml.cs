using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace UsbHelper.Core.Database;

// Writing a draft as a file in the readable layout (#386, #400): block style only, a comment on every key, the
// "How to edit" header, and text that is not plainly safe in a '>' block, so the file needs no quotes or escapes.
public sealed partial class PhilosophyDraft
{
    /// <summary>
    /// The comment beside a cable's type (#434): the kinds the reader accepts, from <see cref="Topology.CableMark.Kinds"/>,
    /// so a user who follows it never writes a kind that does not load.
    /// </summary>
    internal static readonly string CableTypeComment = "the cable type: "
        + string.Join(", ", Topology.CableMark.Kinds.SkipLast(1)) + " or " + Topology.CableMark.Kinds[^1];

    private const string Header = """
        # =============================================================================
        # How to edit
        #   Every key has a short comment saying what it means. Indent with spaces.
        #   In a limit: empty or left out = not stated, a number = the limit,
        #   none = deliberately no limit.
        #   Long text goes in a block: a line ending in '>', then the text indented
        #   below it, with no quotes or escapes.
        """;

    private const int Width = 100;

    // A scope key inside a limit, by rule field (#386): the readable layout's names.
    private static readonly Dictionary<string, string> DeviceScopes = new() { ["camera"] = "cameras", ["audio"] = "audio", ["microphone"] = "microphone", ["speaker"] = "speaker" };

    /// <param name="standard">base.yaml's standard counts (<see cref="HardwareDatabase.StandardCounts"/>): a count that is
    /// one of them is written as <c>counts: chain</c>, any other as an own count under <c>measures</c>.</param>
    public string ToYaml(IReadOnlyDictionary<string, IReadOnlyList<string>> standard)
    {
        var w = new Writer();
        w.Comment("# =============================================================================");
        w.Comment($"# {OneLine().Replace(Name, " ")}  –  {(IsManufacturer ? "Manufacturer guide" : ProAv ? "ProAV philosophy" : "General purpose")}, format v4");
        w.Comment(Header);
        w.Blank();
        w.Text(0, "name", Name, "the name in the menu");
        w.Key(0, "selectable", Selectable ? "true" : "false", "true: it can be picked in the menu");
        w.Key(0, "proav", ProAv ? "1" : "0", "1: ProAV, marked in the menu · 0: general purpose");
        if (Own)
        {
            w.Key(0, "own", "true", "the owner's own numbers: no manufacturer to quote");
        }
        w.Text(0, "link", Link, "the philosophy's own page");
        if (OperatingSystems != null)
        {
            w.Key(0, "operating systems", string.Join(", ", OperatingSystems), "what it covers: a platform or platform/chip; left out = all");
        }
        // A microphone or speaker limit is new: saying so makes an older app list the philosophy as needing a newer one.
        var directions = GuideReaderV4.AudioDirectionKinds.Where(kind => Rules.Any(rule => rule.Devices.Contains(kind)));
        string[] requires = [.. Requires.Except(GuideReaderV4.AudioDirectionKinds), .. directions];
        if (requires.Length > 0)
        {
            w.Key(0, "requires", null, "what this philosophy needs from the app");
            foreach (var each in requires)
            {
                w.Item(2, each);
            }
        }
        if (SignedOff is { } signOff)
        {
            w.Blank();
            w.Key(0, "signed off", null, "who approves this version; the file name ends with the same date");
            w.Text(2, "by", signOff.By, "who approves it");
            w.Text(2, "role", signOff.Role, "their role");
            w.Text(2, "company", signOff.Company, "the company that approves it");
            w.Key(2, "date", signOff.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), "YYYY-MM-DD");
        }
        if (Basis is { } basis)
        {
            w.Blank();
            w.Key(0, "basis", null, "the words the philosophy is built on");
            w.Key(2, "source", basis.Source, "which source below", optional: true);
            w.Text(2, "quote", basis.Quote, "its words, copied exactly");
        }
        WriteSources(w);
        WriteCounts(w, standard);
        WriteLimits(w);
        WriteCables(w);
        if (Notes.Count > 0)
        {
            w.Blank();
            w.Key(0, "notes", null, "background, kept word for word");
            foreach (var note in Notes)
            {
                w.ItemText(2, note);
            }
        }
        return w.ToString();
    }

    private void WriteSources(Writer w)
    {
        if (Sources.Count == 0)
        {
            return;
        }
        w.Blank();
        w.Key(0, "sources", null, "where the rules come from, each with a short name");
        foreach (var source in Sources)
        {
            w.Key(2, source.Id, null, "the short name the rules use");
            // A plain link is the one entry the reader makes from it (#333): written back as 'link', not as 'files'. With
            // files, 'link' is written only when it is not already one of them (a page beside a PDF, say).
            var plainLink = source.Files is [{ IsPdf: false, Url: { } url } only] && only.Name == GuideReaderV4.DefaultName(url) && source.Quotes.Count == 0
                && source.Link == url.ToString();
            var linkField = plainLink ? source.Link : source.Files.Any(file => !file.IsPdf && file.Url?.ToString() == source.Link) ? null : source.Link;
            w.Text(4, "link", linkField, "the web page");
            w.Text(4, "title", source.Title, "the document's title");
            w.Text(4, "author", source.Author, "who wrote it");
            w.Text(4, "version", source.Version, "which version or date");
            w.Text(4, "read", source.Read, "how USB-Helper read it");
            if (!plainLink && source.Files.Count > 0)
            {
                w.Key(4, "files", null, "the documents");
                foreach (var file in source.Files)
                {
                    w.Text(8, "name", file.Name, "the name shown for it", item: true);
                    if (file.IsPdf)
                    {
                        w.Text(8, "pdf", file.Url?.ToString(), "the PDF's address; empty: no public download, open a local copy", keepEmpty: true);
                    }
                    else
                    {
                        w.Text(8, "link", file.Url?.ToString(), "the web page");
                    }
                    w.Text(8, "sha256", file.Sha256, "the PDF's fingerprint, to check a local copy");
                    w.Key(8, "size", file.Size?.ToString(CultureInfo.InvariantCulture), "the PDF's size in bytes", optional: true);
                }
            }
            if (source.Quotes.Count > 0)
            {
                w.Key(4, "quotes", null, "the words quoted, with where they are");
                foreach (var quote in source.Quotes)
                {
                    w.Text(8, "text", quote.Text, "the words, copied exactly", item: true);
                    w.Text(8, "file", quote.File, "which file above");
                    w.Key(8, "page", quote.Page?.ToString(CultureInfo.InvariantCulture), "the page in it", optional: true);
                }
            }
        }
    }

    // Standard counts in the readable form, with one computer_hubs and one active cables for all of them; any count that
    // differs from its standard form, or from the others' evidence, is written out under 'measures'.
    private void WriteCounts(Writer w, IReadOnlyDictionary<string, IReadOnlyList<string>> standard)
    {
        var hubs = Measures.FirstOrDefault(measure => IsStandard(measure, standard) && measure.Counts.Contains(PathElementsComputerHub));
        var cables = Measures.FirstOrDefault(measure => IsStandard(measure, standard) && measure.Counts.Contains(PathElementsCableLength));
        bool Readable(GuideMeasure measure) => IsStandard(measure, standard)
            && (!measure.Counts.Contains(PathElementsComputerHub) || SameHubs(measure, hubs!))
            && (!measure.Counts.Contains(PathElementsCableLength) || SameCables(measure, cables!));
        var readable = Measures.Where(Readable).ToList();
        var own = Measures.Where(measure => !Readable(measure)).ToList();
        if (readable.Count > 0)
        {
            w.Blank();
            w.Key(0, "counts", string.Join(", ", readable.Select(measure => measure.Id)),
                "chain = hubs in front of a device · tiers = USB tiers · room = only the room's hubs");
        }
        if (hubs != null && readable.Contains(hubs))
        {
            w.Blank();
            w.Key(0, "computer_hubs", null, "the hubs inside the computer");
            w.Key(2, "use", string.Join(", ", hubs.ComputerHubFrom.Select(each => each == "detected" ? "measured" : each)),
                "measured = this computer, computer = its file, chip = its chip's file");
            w.Key(2, "if unknown", Unknown(hubs, readable: true),
                "at least = the count is a minimum · measured = what this computer measures · a number = assume that many");
        }
        if (cables != null && readable.Contains(cables) && cables.CableMetresPerTier.Count > 0)
        {
            w.Blank();
            w.Key(0, "active cables", null, "an active cable adds a tier for each of these lengths after the first");
            foreach (var (bus, metres) in cables.CableMetresPerTier.OrderBy(each => each.Key, StringComparer.Ordinal))
            {
                w.Key(2, bus, Number(metres), $"metres, on {(bus == "usb2" ? "USB 2" : "USB 3")}");
            }
        }
        if (own.Count == 0)
        {
            return;
        }
        w.Blank();
        w.Key(0, "measures", null, "counts this philosophy defines itself");
        foreach (var measure in own)
        {
            w.Key(2, measure.Id, null, "a count of its own");
            w.Key(4, "counts", null, "the path elements it adds up");
            foreach (var element in measure.Counts)
            {
                w.Item(6, element);
            }
            if (measure.Weights.Count > 0)
            {
                w.Key(4, "weights", null, "how much an element counts; 1 when not listed");
                foreach (var (element, weight) in measure.Weights)
                {
                    w.Key(6, element, weight.ToString(CultureInfo.InvariantCulture), "times");
                }
            }
            if (measure.Counts.Contains(PathElementsComputerHub))
            {
                w.Key(4, "computer_hub", null, "the evidence for the computer's own hubs");
                w.Key(6, "from", null, "detected = this computer, computer = its file, chip = its chip's file");
                foreach (var each in measure.ComputerHubFrom)
                {
                    w.Item(8, each);
                }
                w.Key(6, "unknown", Unknown(measure, readable: false), "open = the count is a minimum · detected · a number");
            }
            if (measure.CableMetresPerTier.Count > 0)
            {
                w.Key(4, "cable_length", null, "an active cable adds a tier per these metres after the first");
                foreach (var (bus, metres) in measure.CableMetresPerTier.OrderBy(each => each.Key, StringComparer.Ordinal))
                {
                    w.Key(6, $"{bus}_metres_per_tier", Number(metres), $"metres, on {(bus == "usb2" ? "USB 2" : "USB 3")}");
                }
            }
        }
    }

    private const string PathElementsComputerHub = Topology.PathElements.ComputerHub;
    private const string PathElementsCableLength = Topology.PathElements.CableLength;

    private static bool IsStandard(GuideMeasure measure, IReadOnlyDictionary<string, IReadOnlyList<string>> standard) =>
        standard.TryGetValue(measure.Id, out var adds) && adds.SequenceEqual(measure.Counts) && measure.Weights.Count == 0;

    private static bool SameHubs(GuideMeasure a, GuideMeasure b) =>
        a.ComputerHubFrom.SequenceEqual(b.ComputerHubFrom) && a.ComputerHubUnknown == b.ComputerHubUnknown && a.ComputerHubUnknownDetected == b.ComputerHubUnknownDetected;

    private static bool SameCables(GuideMeasure a, GuideMeasure b) =>
        a.CableMetresPerTier.Count == b.CableMetresPerTier.Count && a.CableMetresPerTier.All(each => b.CableMetresPerTier.TryGetValue(each.Key, out var other) && other == each.Value);

    private static string Unknown(GuideMeasure measure, bool readable) =>
        measure.ComputerHubUnknown is { } count ? count.ToString(CultureInfo.InvariantCulture)
        : measure.ComputerHubUnknownDetected ? readable ? "measured" : "detected"
        : readable ? "at least" : "open";

    // The rules as limits: per count its own numbers, then its scopes, nested as the readable layout allows (a platform,
    // then cameras or audio, then a bus). A rule with several device kinds, several platforms or a kind the layout has
    // no scope for (HID) is written in the full form under 'rules'.
    private void WriteLimits(Writer w)
    {
        static bool Readable(GuideRule rule) => rule.On.Count <= 1 && (rule.Devices.Count == 0 || (rule.Devices.Count == 1 && DeviceScopes.ContainsKey(rule.Devices[0])));
        var readable = Rules.Where(Readable).ToList();
        if (readable.Count > 0)
        {
            w.Blank();
            w.Key(0, "limits", null, "the numbers, for every device unless a scope below says otherwise");
            foreach (var measure in readable.Select(rule => rule.Measure).Distinct())
            {
                w.Key(2, measure, null, $"what '{measure}' may reach");
                var rules = readable.Where(rule => rule.Measure == measure).ToList();
                WriteScope(w, 4, rules, []);
            }
        }
        var full = Rules.Where(rule => !Readable(rule)).ToList();
        if (full.Count == 0)
        {
            return;
        }
        w.Blank();
        w.Key(0, "rules", null, "limits the readable form above cannot hold");
        foreach (var rule in full)
        {
            w.Key(4, "measure", rule.Measure, "the count it limits", item: true);
            w.Key(4, "bus", rule.Bus, "usb2 or usb3; left out: both", optional: true);
            if (rule.Devices.Count > 0)
            {
                w.Key(4, "devices", null, "the device kinds it is for");
                foreach (var kind in rule.Devices)
                {
                    w.Item(6, kind);
                }
            }
            if (rule.On.Count > 0)
            {
                w.Key(4, "on", null, "the systems it is for: <os> or <os>/<chip>");
                foreach (var platform in rule.On)
                {
                    w.Item(6, platform);
                }
            }
            WriteNumbers(w, 4, rule);
        }
    }

    // One level of a limit: the rule with exactly this scope, then each narrower scope in the order the rules give.
    private static void WriteScope(Writer w, int indent, List<GuideRule> rules, string[] scope)
    {
        if (rules.FirstOrDefault(rule => Scope(rule).SequenceEqual(scope)) is { } here)
        {
            WriteNumbers(w, indent, here);
        }
        foreach (var next in rules.Select(rule => Scope(rule)).Where(each => each.Length > scope.Length && each.Take(scope.Length).SequenceEqual(scope))
            .Select(each => each[scope.Length]).Distinct())
        {
            var comment = next switch
            {
                "usb2" => "only on USB 2",
                "usb3" => "only on USB 3",
                "cameras" => "for cameras",
                "audio" => "for audio",
                "microphone" => "for microphones",
                "speaker" => "for speakers",
                _ => $"{next[3..]} only",
            };
            w.Key(indent, next, null, comment);
            WriteScope(w, indent + 2, rules, [.. scope, next]);
        }
    }

    // A rule's scope keys, outermost first: "on windows/intel", then "cameras" or "audio", then "usb2" or "usb3".
    private static string[] Scope(GuideRule rule) =>
        [.. rule.On.Select(each => $"on {each}"), .. rule.Devices.Select(kind => DeviceScopes[kind]), .. rule.Bus is { } bus ? [bus] : Array.Empty<string>()];

    private static void WriteNumbers(Writer w, int indent, GuideRule rule)
    {
        w.Key(indent, "recommended", rule.RecommendedNone ? "none" : rule.Recommended?.ToString(CultureInfo.InvariantCulture), "a warning above this", optional: true);
        w.Key(indent, "max", rule.MaxNone ? "none" : rule.Max?.ToString(CultureInfo.InvariantCulture), "a fault above this", optional: true);
        w.Key(indent, "source", rule.Source, "which source above", optional: true);
        w.Text(indent, "quote", rule.Quote, "its words, copied exactly");
    }

    private void WriteCables(Writer w)
    {
        if (CableNotes.Count == 0 && CableModels.Count == 0)
        {
            return;
        }
        w.Blank();
        w.Key(0, "cables", null, "notes on cable lengths and approved cable models; they never change a result");
        if (CableNotes.Count > 0)
        {
            w.Key(2, "notes", null, "shown beside a cable of that type");
            foreach (var note in CableNotes)
            {
                w.Key(6, "type", note.Type, CableTypeComment, item: true);
                w.Key(6, "bus", note.Bus, "usb2 or usb3; left out: both", optional: true);
                w.Text(6, "text", note.Text, "the note shown beside the cable");
                w.Key(6, "source", note.Source, "which source above", optional: true);
                w.Text(6, "quote", note.Quote, "its words, copied exactly");
            }
        }
        if (CableModels.Count > 0)
        {
            w.Key(2, "models", null, "cables this philosophy names");
            foreach (var model in CableModels)
            {
                w.Text(6, "name", model.Name, "the model's name", item: true);
                w.Key(6, "type", model.Type, CableTypeComment);
                w.Key(6, "length", Number(model.Length), "in metres");
                w.Key(6, "bus", model.Bus switch { Detection.UsbBus.Usb2 => "usb2", Detection.UsbBus.Usb3 => "usb3", _ => null }, "usb2 or usb3; left out: both", optional: true);
                w.Text(6, "speed", model.Speed, "the data speed, as stated");
                w.Key(6, "hubs", model.Hubs?.ToString(CultureInfo.InvariantCulture), "hubs inside it", optional: true);
                w.Key(6, "tiers", model.Tiers?.ToString(CultureInfo.InvariantCulture), "tiers it adds", optional: true);
                if (!model.HostAllowed)
                {
                    w.Key(6, "host", "false", "false: not to be used as the cable from the computer");
                }
                w.Text(6, "note", model.Note, "shown with the model");
                w.Key(6, "source", model.Source, "which source above", optional: true);
            }
        }
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex OneLine();

    private static string Number(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    // The lines of the file. A key's comment follows two spaces and '#', as the lint (ReadableLayoutTests) asks.
    private sealed partial class Writer
    {
        private readonly StringBuilder text = new();

        public void Comment(string comment) => text.Append(comment.TrimEnd()).Append('\n');

        public void Blank() => text.Append('\n');

        /// <summary>
        /// A key with a plain value (a number, a word, a date, a list of names) or, with null, nothing after it. As a list
        /// item (<paramref name="item"/>), the key sits at <paramref name="indent"/> with its "- " before it.
        /// </summary>
        public void Key(int indent, string key, string? value, string comment, bool optional = false, bool item = false)
        {
            if (value == null && optional)
            {
                return;
            }
            Line(indent, key, value, comment, item);
        }

        /// <summary>A key with text: plain when that is safe, else in a '>' block. Left out when there is no text.</summary>
        public void Text(int indent, string key, string? value, string comment, bool item = false, bool keepEmpty = false)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                if (keepEmpty)
                {
                    Line(indent, key, null, comment, item);
                }
                return;
            }
            if (Plain(value) && indent + key.Length + value.Length < Width)
            {
                Line(indent, key, value, comment, item);
                return;
            }
            Line(indent, key, ">", comment, item);
            Block(indent + 2, value);
        }

        /// <summary>A list item with a plain word.</summary>
        public void Item(int indent, string value) => text.Append(' ', indent).Append("- ").Append(value).Append('\n');

        /// <summary>A list item that is text, always in a '>' block, as the notes are written.</summary>
        public void ItemText(int indent, string value)
        {
            text.Append(' ', indent).Append("- >\n");
            Block(indent + 2, value);
        }

        private void Line(int indent, string key, string? value, string comment, bool item)
        {
            text.Append(' ', item ? indent - 2 : indent).Append(item ? "- " : "").Append(key).Append(':');
            if (value != null)
            {
                text.Append(' ').Append(value);
            }
            text.Append("  # ").Append(comment).Append('\n');
        }

        // Folded text: lines broken only at single spaces, which a '>' block reads back as single spaces; each line break
        // in the text is an empty line, which a '>' block reads back as one.
        private void Block(int indent, string value)
        {
            var paragraphs = value.Replace("\r\n", "\n", StringComparison.Ordinal).Trim().Split('\n');
            for (var i = 0; i < paragraphs.Length; i++)
            {
                if (i > 0)
                {
                    text.Append('\n');
                }
                if (paragraphs[i].Length == 0)
                {
                    continue;
                }
                var line = new StringBuilder();
                foreach (var word in paragraphs[i].Split(' '))
                {
                    // Never at a run of spaces: the break folds back into one space only.
                    if (line.Length > 0 && word.Length > 0 && line[^1] != ' ' && indent + line.Length + 1 + word.Length > Width)
                    {
                        text.Append(' ', indent).Append(line).Append('\n');
                        line.Clear();
                    }
                    else if (line.Length > 0)
                    {
                        line.Append(' ');
                    }
                    line.Append(word);
                }
                text.Append(' ', indent).Append(line).Append('\n');
            }
        }

        // Text that YAML reads back as the same text without quotes: it starts with a letter, holds no ': ', no '#' after
        // whitespace, no braces, brackets, quotes or backslashes, and is not true, false or null (nor the words older
        // YAML readers take as such).
        private static bool Plain(string value) =>
            PlainText().IsMatch(value) && !value.Contains(": ", StringComparison.Ordinal) && !CommentStart().IsMatch(value)
            && !value.EndsWith(':') && !Reserved.Contains(value.ToLowerInvariant());

        private static readonly HashSet<string> Reserved = ["true", "false", "null", "yes", "no", "on", "off", "y", "n", "~"];

        [GeneratedRegex(@"\s#")]
        private static partial Regex CommentStart();

        [GeneratedRegex(@"^[\p{L}][^\n{}\[\]""'\\]*[^\s]$|^[\p{L}]$")]
        private static partial Regex PlainText();

        public override string ToString() => text.ToString();
    }
}
