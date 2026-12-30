using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using UsbHelper.App.Resources;
using UsbHelper.Core.Database;

namespace UsbHelper.App.ViewModels;

// The answers as a philosophy and back (#403): a loaded philosophy fills every question, ToDraft makes the file from the
// answers, the review checks it, and the save writes it. The draft kept on closing (#402) holds the answers as typed.
public sealed partial class PhilosophyWizardViewModel
{
    /// <summary>A wizard with every answer of a philosophy filled in (#403), as "Wizard..." opens it.</summary>
    public static PhilosophyWizardViewModel From(PhilosophyDraft draft, HardwareDatabase? database = null)
    {
        var wizard = new PhilosophyWizardViewModel(database)
        {
            IsManufacturer = draft.IsManufacturer,
            proAv = draft.ProAv,
            own = draft.Own,
            selectable = draft.Selectable,
            Name = draft.Name,
            Id = draft.Id,
            Link = draft.Link ?? "",
            OperatingSystems = draft.OperatingSystems == null ? "" : string.Join(", ", draft.OperatingSystems),
            BasisSource = draft.Basis?.Source ?? "",
            BasisQuote = draft.Basis?.Quote ?? "",
            Requires = string.Join('\n', draft.Requires),
            Notes = string.Join("\n\n", draft.Notes),
        };
        foreach (var source in draft.Sources)
        {
            wizard.Sources.Add(WizardSource.From(source));
        }
        // The rules before the counts, so each keeps its place in the file.
        foreach (var rule in draft.Rules)
        {
            var limit = WizardLimit.From(rule);
            if (limit.IsPlain && !wizard.limits.ContainsKey(rule.Measure))
            {
                var own = wizard.Limit(rule.Measure);
                (own.Recommended, own.Max, own.Quote, own.Source) = (limit.Recommended, limit.Max, limit.Quote, limit.Source);
            }
            else
            {
                wizard.SpecialCases.Add(wizard.Ordered(limit));
            }
        }
        // One answer for the computer's hubs and one for active cables, from the first standard count with them, as the
        // file's readable form writes them; else from the first count. A count whose evidence differs keeps its own, as a
        // count of its own, even with a standard name: the file writes it under 'measures' too (#403 review).
        bool Standard(GuideMeasure measure) => wizard.IsStandard(measure);
        var hubs = Shared(draft, ComputerHub, Standard);
        var cables = Shared(draft, CableLength, Standard);
        foreach (var measure in draft.Measures)
        {
            if (Standard(measure) && (hubs == null || !measure.Counts.Contains(ComputerHub) || SameHubs(measure, hubs))
                && (cables == null || !measure.Counts.Contains(CableLength) || SameMetres(measure, cables)))
            {
                wizard.countOrder.Add(measure.Id);
                _ = measure.Id switch { "chain" => wizard.chain = true, "tiers" => wizard.tiers = true, _ => wizard.room = true };
            }
            else
            {
                wizard.OwnCounts.Add(WizardMeasure.From(measure));
            }
        }
        if (hubs != null)
        {
            // Kept as the file has it, so a file opened and saved is unchanged; judging takes every hardware fact (#659).
            (wizard.useMeasured, wizard.useComputer, wizard.useChip) =
                (hubs.ComputerHubFrom.Contains("detected"), hubs.ComputerHubFrom.Contains("computer"), hubs.ComputerHubFrom.Contains("chip"));
            wizard.IfUnknown = UnknownText(hubs);
        }
        if (cables != null)
        {
            wizard.usb2Metres = Metres(cables.CableMetresPerTier.GetValueOrDefault("usb2"));
            wizard.usb3Metres = Metres(cables.CableMetresPerTier.GetValueOrDefault("usb3"));
        }
        foreach (var (own, measure) in wizard.OwnCounts.Select(own => (own, draft.Measures.First(measure => measure.Id == own.Id))))
        {
            if (hubs != null && measure.Counts.Contains(ComputerHub))
            {
                own.HubsFrom = HubsText(measure) == HubsText(hubs) ? "" : HubsText(measure);
                own.IfUnknown = UnknownText(measure) == UnknownText(hubs) ? "" : UnknownText(measure);
            }
            if (measure.Counts.Contains(CableLength) && (cables == null || !SameMetres(measure, cables)))
            {
                (own.Usb2Metres, own.Usb3Metres) = (Metres(measure.CableMetresPerTier.GetValueOrDefault("usb2")), Metres(measure.CableMetresPerTier.GetValueOrDefault("usb3")));
            }
        }
        foreach (var note in draft.CableNotes)
        {
            wizard.CableNotes.Add(WizardCableNote.From(note));
        }
        foreach (var model in draft.CableModels)
        {
            wizard.CableModels.Add(WizardCableModel.From(model));
        }
        if (draft.SignedOff is { } signOff)
        {
            (wizard.SignBy, wizard.SignRole, wizard.SignCompany) = (signOff.By, signOff.Role ?? "", signOff.Company ?? "");
            wizard.SignDate = signOff.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }
        wizard.Rebuild();
        wizard.Current = wizard.Questions[0];
        return wizard;
    }

    private static string Metres(double metres) => metres > 0 ? metres.ToString("0.###", CultureInfo.InvariantCulture) : "";

    // The measure the shared answer comes from: the first standard count with the element, else the first count with it.
    private static GuideMeasure? Shared(PhilosophyDraft draft, string element, Func<GuideMeasure, bool> standard)
    {
        var candidates = draft.Measures.Where(measure => measure.Counts.Contains(element)).ToList();
        return candidates.FirstOrDefault(standard) ?? candidates.FirstOrDefault();
    }

    // A standard count, as base.yaml defines it, with no weights: the readable form can write it as 'counts: <name>'.
    private bool IsStandard(GuideMeasure measure) =>
        StandardCounts.Contains(measure.Id) && standard.TryGetValue(measure.Id, out var adds) && adds.SequenceEqual(measure.Counts) && measure.Weights.Count == 0;

    private static bool SameHubs(GuideMeasure a, GuideMeasure b) =>
        a.ComputerHubFrom.SequenceEqual(b.ComputerHubFrom) && a.ComputerHubUnknown == b.ComputerHubUnknown && a.ComputerHubUnknownDetected == b.ComputerHubUnknownDetected;

    private static string HubsText(GuideMeasure measure) => string.Join(", ", measure.ComputerHubFrom.Select(each => each == "detected" ? "measured" : each));

    private static string UnknownText(GuideMeasure measure) =>
        measure.ComputerHubUnknown?.ToString(CultureInfo.InvariantCulture) ?? (measure.ComputerHubUnknownDetected ? "measured" : "at least");

    private static bool SameMetres(GuideMeasure a, GuideMeasure b) =>
        a.CableMetresPerTier.Count == b.CableMetresPerTier.Count && a.CableMetresPerTier.All(each => b.CableMetresPerTier.GetValueOrDefault(each.Key) == each.Value);

    /// <summary>The philosophy the answers make (#403): what the review shows and the save writes.</summary>
    public PhilosophyDraft ToDraft()
    {
        var manufacturer = IsManufacturer == true;
        List<string> from = [.. new[] { (UseMeasured, "detected"), (UseComputer, "computer"), (UseChip, "chip") }.Where(each => each.Item1).Select(each => each.Item2)];
        var metres = MetresOf(Usb2Metres, Usb3Metres);
        // An own count's own evidence, where it gives one; else the shared answers of section 5.
        GuideMeasure Measure(string id, IReadOnlyList<string> elements, IReadOnlyDictionary<string, int> weights, WizardMeasure? own = null)
        {
            var ownFrom = own == null || own.HubsFrom.Trim().Length == 0 ? null
                : WizardItem.Split(own.HubsFrom).Select(each => each == "measured" ? "detected" : each).ToList();
            var whenUnknown = own == null || own.IfUnknown.Trim().Length == 0 ? IfUnknown.Trim() : own.IfUnknown.Trim();
            var ownMetres = own == null || own.Usb2Metres.Trim().Length + own.Usb3Metres.Trim().Length == 0 ? null : MetresOf(own.Usb2Metres, own.Usb3Metres);
            var hubs = elements.Contains(ComputerHub);
            return new(id, elements, weights, hubs ? ownFrom ?? from : [], hubs ? (int?)WizardItem.Whole(whenUnknown) : null, 0)
            {
                ComputerHubUnknownDetected = hubs && whenUnknown == "measured",
                CableMetresPerTier = elements.Contains(CableLength) ? ownMetres ?? metres : new Dictionary<string, double>(),
            };
        }
        var counts = AllCounts;
        var plain = limits.Values.Where(limit => counts.Contains(limit.Measure) && !limit.IsEmpty);
        return new PhilosophyDraft
        {
            Id = manufacturer ? Id.Trim() : CustomGuide.Id,
            Name = Name.Trim(),
            Selectable = selectable,
            ProAv = manufacturer || ProAv,
            Own = !manufacturer && (own || ProAv),
            Link = WizardSource.Text(Link),
            OperatingSystems = OperatingSystems.Trim().Length == 0 ? null : [.. WizardItem.Split(OperatingSystems)],
            Basis = BasisSource.Trim().Length + BasisQuote.Trim().Length == 0 ? null : new DraftBasis(WizardSource.Text(BasisSource), WizardSource.Text(BasisQuote)),
            Requires = [.. Requires.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)],
            Sources = [.. Sources.Select(source => source.ToSource())],
            Measures =
            [
                .. Counts.Select(count => Measure(count, standard.GetValueOrDefault(count) ?? [], new Dictionary<string, int>())),
                .. OwnCounts.Where(count => count.Id.Trim().Length > 0).Select(count => Measure(count.Id.Trim(), WizardItem.Split(count.Elements), count.WeightMap ?? new Dictionary<string, int>(), count)),
            ],
            Rules = [.. plain.Concat(SpecialCases).OrderBy(limit => order.GetValueOrDefault(limit)).Select(limit => limit.ToRule())],
            CableNotes = [.. CableNotes.Select(note => note.ToNote())],
            CableModels = [.. CableModels.Select(model => model.ToModel())],
            Notes = [.. Paragraphs().Split(Notes.Replace("\r\n", "\n", StringComparison.Ordinal).Trim()).Select(note => note.Trim()).Where(note => note.Length > 0)],
            SignedOff = SignBy.Trim().Length > 0 && Date(SignDate) is { } date ? new GuideSignOff(SignBy.Trim(), WizardSource.Text(SignRole), WizardSource.Text(SignCompany), date) : null,
        };
    }

    private static Dictionary<string, double> MetresOf(string usb2, string usb3)
    {
        var metres = new Dictionary<string, double>();
        foreach (var (bus, text) in new[] { ("usb2", usb2), ("usb3", usb3) })
        {
            if (WizardItem.Whole(text) is { } value)
            {
                metres[bus] = value;
            }
        }
        return metres;
    }

    [GeneratedRegex(@"\n\s*\n")]
    private static partial Regex Paragraphs();

    // The review (#403): the file, what stops its save with the question it belongs to, the summary and the open flags.
    private void Review()
    {
        var draft = ToDraft();
        Yaml = draft.ToYaml(standard);
        FileName = draft.FileName;
        var found = new List<(string Key, string Text)>();
        found.AddRange(Checks());
        found.AddRange(draft.Problems().Select(problem => (QuestionOf(problem), problem.Message)));
        if (found.Count == 0 && database != null)
        {
            found.AddRange(draft.LoadErrors(database, Yaml).Select(error => (QuestionAt(Yaml, error.Line), error.ToString())));
        }
        // A required question still open, when nothing above names it.
        foreach (var question in Questions.Where(question => question.IsRequired && !question.IsAnswered && question.Key != "review"))
        {
            if (found.All(each => each.Key != question.Key))
            {
                found.Add((question.Key, string.Format(CultureInfo.CurrentCulture, Strings.WizardProblemOpen, question.Number, question.Title)));
            }
        }
        Problems.Clear();
        foreach (var (key, text) in found)
        {
            Problems.Add(new WizardProblem(key, text, new RelayCommand(() => GoTo(key))));
        }
        Summary = SummaryOf(draft);
        var flags = Questions.Where(question => question.IsFlagged).Select(question => $"{question.Number} {question.Title}").ToList();
        OpenFlags = flags.Count == 0 ? Strings.WizardNoFlags : string.Join('\n', flags);
        foreach (var changed in new[] { nameof(Yaml), nameof(FileName), nameof(Summary), nameof(OpenFlags), nameof(HasProblems) })
        {
            OnPropertyChanged(changed);
        }
        SaveCommand.Refresh();
    }

    /// <summary>The review lists problems; "No problems" otherwise.</summary>
    public bool HasProblems => Problems.Count > 0;

    // What the wizard checks itself: answers the file cannot hold as typed.
    private IEnumerable<(string Key, string Text)> Checks()
    {
        foreach (var limit in limits.Values.Where(limit => AllCounts.Contains(limit.Measure)).Concat(SpecialCases))
        {
            var key = limit.IsPlain && limits.ContainsValue(limit) ? $"limit:{limit.Measure}" : "special";
            foreach (var text in new[] { limit.Recommended, limit.Max }.Where(text => text.Trim().Length > 0 && text.Trim() != "none" && WizardItem.Whole(text) == null))
            {
                yield return (key, string.Format(CultureInfo.CurrentCulture, Strings.WizardProblemNumber, limit.Measure, text.Trim()));
            }
        }
        if (Link.Trim().Length > 0 && !(Uri.TryCreate(Link.Trim(), UriKind.Absolute, out var page) && page.Scheme is "http" or "https"))
        {
            yield return ("name", string.Format(CultureInfo.CurrentCulture, Strings.WizardProblemLink, Link.Trim()));
        }
        foreach (var source in Sources)
        {
            foreach (var text in source.NotAddresses)
            {
                yield return ("source", string.Format(CultureInfo.CurrentCulture, Strings.WizardProblemAddress, source.Id, text));
            }
        }
        foreach (var count in OwnCounts)
        {
            if (WizardItem.Split(count.HubsFrom).Any(each => each is not ("measured" or "computer" or "chip"))
                || !(count.IfUnknown.Trim() is "" or "at least" or "measured" || WizardItem.Whole(count.IfUnknown) != null)
                || !WizardItem.EmptyOrWhole(count.Usb2Metres) || !WizardItem.EmptyOrWhole(count.Usb3Metres))
            {
                yield return ("counts", string.Format(CultureInfo.CurrentCulture, Strings.WizardProblemOwnEvidence, count.Id));
            }
            if (StandardCounts.Contains(count.Id.Trim()) && (Counts.Contains(count.Id.Trim())
                || count.HubsFrom.Trim().Length + count.IfUnknown.Trim().Length + count.Usb2Metres.Trim().Length + count.Usb3Metres.Trim().Length == 0))
            {
                yield return ("counts", string.Format(CultureInfo.CurrentCulture, Strings.WizardProblemOwnName, count.Id.Trim()));
            }
            foreach (var element in WizardItem.Split(count.Elements).Where(element => !WizardMeasure.Known.Contains(element)))
            {
                yield return ("counts", string.Format(CultureInfo.CurrentCulture, Strings.WizardProblemElement, count.Id, element));
            }
            if (count.WeightMap == null)
            {
                yield return ("counts", string.Format(CultureInfo.CurrentCulture, Strings.WizardProblemWeights, count.Id));
            }
        }
        if (Questions.Any(question => question.Key == "hubs.unknown") && !(IfUnknown.Trim() is "at least" or "measured" || WizardItem.Whole(IfUnknown) != null))
        {
            yield return ("hubs.unknown", string.Format(CultureInfo.CurrentCulture, Strings.WizardProblemUnknown, IfUnknown.Trim()));
        }
        foreach (var text in new[] { Usb2Metres, Usb3Metres }.Where(text => !WizardItem.EmptyOrWhole(text)))
        {
            yield return ("cables.length", string.Format(CultureInfo.CurrentCulture, Strings.WizardProblemMetres, text.Trim()));
        }
        foreach (var model in CableModels.Where(model => !WizardItem.EmptyOrWhole(model.Hubs) || !WizardItem.EmptyOrWhole(model.Tiers)))
        {
            yield return ("cables", string.Format(CultureInfo.CurrentCulture, Strings.WizardProblemCableNumbers, model.Name));
        }
        if (Date(SignDate) == null)
        {
            yield return ("signoff", Strings.WizardProblemDate);
        }
    }

    // A problem of the draft (#400) by its question: "Limit 'chain'" is the count's own limit unless it is about a scope.
    private string QuestionOf(DraftProblem problem)
    {
        if (problem.Question.StartsWith("Limit '", StringComparison.Ordinal))
        {
            var measure = problem.Question[7..^1];
            var scoped = Regex.IsMatch(problem.Message, $"^The limit for {Regex.Escape(measure)} (on|for) ") || problem.Message.Contains("is not one of the counts", StringComparison.Ordinal);
            return !scoped && Questions.Any(question => question.Key == $"limit:{measure}") ? $"limit:{measure}" : "special";
        }
        return problem.Question switch
        {
            "Name" => "name",
            "Source" when problem.Message.Contains("built on", StringComparison.Ordinal) => "basis",
            "Source" => "source",
            "Counts" => "counts",
            "Cables" => "cables",
            "Active cables" => "cables.length",
            _ => "signoff",
        };
    }

    // A load error by its line: the question of the top-level key it is under, and for a limit the count it is for.
    private string QuestionAt(string yaml, int line)
    {
        var lines = yaml.Split('\n');
        string? top = null;
        string? second = null;
        for (var i = Math.Min(line, lines.Length) - 1; i >= 0 && top == null; i--)
        {
            var text = lines[i];
            if (text.Length == 0 || text.TrimStart().StartsWith('#'))
            {
                continue;
            }
            if (!char.IsWhiteSpace(text[0]))
            {
                top = text.Split(':')[0];
            }
            else if (second == null && text.StartsWith("  ", StringComparison.Ordinal) && !char.IsWhiteSpace(text[2]))
            {
                second = text.Trim().Split(':')[0];
            }
        }
        var key = top switch
        {
            "name" or "selectable" => "name",
            "proav" or "own" => "type",
            "signed off" => "signoff",
            "basis" => "basis",
            "sources" => "source",
            "counts" or "measures" => "counts",
            "computer_hubs" => "hubs.unknown",
            "active cables" => "cables.length",
            "limits" => $"limit:{second}",
            "rules" => "special",
            "cables" => "cables",
            "requires" => "requires",
            "notes" => "notes",
            _ => "review",
        };
        return Questions.Any(question => question.Key == key) ? key : top == "limits" ? "special" : "review";
    }

    private string SummaryOf(PhilosophyDraft draft)
    {
        string Numbers(GuideRule rule) => string.Join(", ", new[]
        {
            rule.RecommendedNone ? $"{Strings.WizardRecommended} none" : rule.Recommended is { } recommended ? $"{Strings.WizardRecommended} {recommended}" : null,
            rule.MaxNone ? $"{Strings.WizardMax} none" : rule.Max is { } max ? $"{Strings.WizardMax} {max}" : null,
        }.OfType<string>());
        var lines = new List<string>
        {
            $"{(draft.Name.Length > 0 ? draft.Name : "?")} · {(draft.IsManufacturer ? Strings.WizardManufacturer : Strings.WizardCustom)}",
            $"{Strings.WizardSectionCounts}: " + string.Join("; ", draft.Measures.Select(measure =>
                draft.Rules.FirstOrDefault(rule => rule.Measure == measure.Id && rule.Bus == null && rule.Devices.Count == 0 && rule.On.Count == 0) is { } rule
                    ? $"{measure.Id} ({Numbers(rule)})" : measure.Id)),
        };
        if (draft.Measures.FirstOrDefault(measure => measure.Counts.Contains(ComputerHub)) is { } hubs)
        {
            lines.Add($"{Strings.WizardSectionHubs}: {HubsText(hubs)}; {IfUnknown.Trim()}");
        }
        lines.Add($"{Strings.WizardSectionSource}: {(draft.Sources.Count == 0 ? "-" : string.Join(", ", draft.Sources.Select(source => source.Id)))}");
        lines.Add($"{Strings.WizardSectionSpecial}: {SpecialCases.Count}");
        lines.Add($"{Strings.WizardSectionCables}: {draft.CableNotes.Count} + {draft.CableModels.Count}");
        lines.Add($"{Strings.WizardSectionNotes}: {draft.Notes.Count}");
        lines.Add(draft.SignedOff is { } signOff
            ? string.Format(CultureInfo.CurrentCulture, Strings.WizardSummarySignOff, signOff.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), signOff.By,
                string.Join(", ", new[] { signOff.Role, signOff.Company }.OfType<string>()) is { Length: > 0 } who ? $" ({who})" : "")
            : Strings.WizardNotSignedOff);
        return string.Join('\n', lines);
    }

    // Save as Custom through Saver, or Export a manufacturer philosophy through the window's file picker.
    private void Save()
    {
        Review();
        if (!CanSave)
        {
            return;
        }
        if (IsManufacturer == true)
        {
            ExportRequested?.Invoke(this, new WizardExport(FileName!, Yaml));
            return;
        }
        Done(Saver == null ? Strings.WizardNotSaved : Saver(FileName!, Yaml), FileName!);
    }

    /// <summary>Export: the window asks where to save the file, then calls <see cref="Done"/>.</summary>
    public event EventHandler<WizardExport>? ExportRequested;

    /// <summary>The save ended: <paramref name="error"/> is null when <paramref name="file"/> was written.</summary>
    public void Done(string? error, string file)
    {
        Status = error ?? string.Format(CultureInfo.CurrentCulture, Strings.WizardSaved, file);
        if (error == null)
        {
            Saved?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The answers, the flags and the current question, to keep as a draft when the window closes (#387).</summary>
    public string DraftJson() => JsonSerializer.Serialize(new WizardDraft(
        IsManufacturer,
        [.. Sources.Select(source => new WizardDraftSource(source.Id, source.Title, source.Link, source.Pdf, source.Version, source.Author)
        {
            Read = source.Read,
            Original = source.Original == null ? null : JsonSerializer.Serialize(source.Original),
        })],
        [.. Counts],
        [.. limits.Values.Where(limit => AllCounts.Contains(limit.Measure) || !limit.IsEmpty).Concat(SpecialCases).OrderBy(limit => order.GetValueOrDefault(limit)).Select(limit =>
            new WizardDraftLimit(limit.Measure, limit.Recommended, limit.Max, limit.Quote, limit.Source, null)
            {
                Bus = limit.Bus,
                Devices = limit.Devices,
                On = limit.On,
                Special = SpecialCases.Contains(limit),
            })],
        UseMeasured, UseComputer, UseChip, IfUnknown, [.. flagged.Order(StringComparer.Ordinal)], Current?.Key)
    {
        ProAv = ProAv,
        Own = own,
        Selectable = selectable,
        Name = Name,
        Id = Id,
        Link = Link,
        OperatingSystems = OperatingSystems,
        Origins = origins.Count == 0 ? null : new Dictionary<string, string>(origins),
        ConversionNotes = conversionNotes.Count == 0 ? null : new Dictionary<string, string>(conversionNotes),
        BasisSource = BasisSource,
        BasisQuote = BasisQuote,
        OwnCounts = [.. OwnCounts.Select(count => new[] { count.Id, count.Elements, count.Weights, count.HubsFrom, count.IfUnknown, count.Usb2Metres, count.Usb3Metres })],
        Usb2Metres = Usb2Metres,
        Usb3Metres = Usb3Metres,
        CableNotes = [.. CableNotes.Select(note => new[] { note.Type, note.Bus, note.Text, note.Source, note.Quote })],
        CableModels = [.. CableModels.Select(model => new[] { model.Name, model.Type, model.Length, model.Bus, model.Speed, model.Hubs, model.Tiers, model.Host ? "true" : "false", model.Note, model.Source })],
        Requires = Requires,
        Notes = Notes,
        SignBy = SignBy,
        SignRole = SignRole,
        SignCompany = SignCompany,
        SignDate = SignDate,
    });

    /// <summary>The guide a new philosophy starts from: USB Standard, the USB-IF specification's limits.</summary>
    public const string UsbIfGuide = Guide.BaseId;

    /// <summary>
    /// A new philosophy, started from the USB-IF standard: its counts, limits and computer hubs, on every system. The type,
    /// name and sign-off are left to answer. Null when the database has no USB Standard guide.
    /// </summary>
    public static PhilosophyWizardViewModel? FromUsbIf(HardwareDatabase? database)
    {
        if (database?.Guides.GetValueOrDefault(UsbIfGuide) is not { } usbIf)
        {
            return null;
        }
        var wizard = From(PhilosophyDraft.From(usbIf), database);
        wizard.IsManufacturer = null;
        (wizard.proAv, wizard.own, wizard.selectable) = (false, false, true);
        (wizard.Name, wizard.Id, wizard.Link, wizard.OperatingSystems, wizard.Notes) = ("", "", "", "", "");
        (wizard.SignBy, wizard.SignRole, wizard.SignCompany) = ("", "", "");
        wizard.SignDate = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        wizard.StartedFromUsbIf = true;
        wizard.GoTo("type");
        return wizard;
    }

    /// <summary>A wizard opened on a draft kept by <see cref="DraftJson"/>; a fresh one when it cannot be read.</summary>
    public static PhilosophyWizardViewModel FromDraft(string? json, HardwareDatabase? database = null)
    {
        var wizard = new PhilosophyWizardViewModel(database);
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
            return FromUsbIf(database) ?? wizard;
        }
        wizard.IsManufacturer = draft.IsManufacturer;
        (wizard.proAv, wizard.own, wizard.selectable) = (draft.ProAv, draft.Own, draft.Selectable ?? true);
        (wizard.Name, wizard.Id, wizard.BasisSource, wizard.BasisQuote) = (draft.Name ?? "", draft.Id ?? "", draft.BasisSource ?? "", draft.BasisQuote ?? "");
        (wizard.Link, wizard.OperatingSystems) = (draft.Link ?? "", draft.OperatingSystems ?? "");
        foreach (var source in draft.Sources ?? [])
        {
            if (source == null)
            {
                continue;
            }
            wizard.Sources.Add(new WizardSource
            {
                Original = Original(source.Original),
                Id = source.Id ?? "",
                Title = source.Title ?? "",
                Link = source.Link ?? "",
                Pdf = source.Pdf ?? "",
                Version = source.Version ?? "",
                Author = source.Author ?? "",
                Read = source.Read ?? "",
            });
        }
        foreach (var limit in (draft.Limits ?? []).OfType<WizardDraftLimit>().Where(limit => !string.IsNullOrWhiteSpace(limit.Measure)))
        {
            var answer = limit.Special ? wizard.Ordered(new WizardLimit(limit.Measure!.Trim())) : wizard.Limit(limit.Measure!.Trim());
            (answer.Bus, answer.On) = (limit.Bus ?? "", limit.On ?? "");
            answer.Load(limit.Devices ?? "");
            (answer.Recommended, answer.Max, answer.Quote, answer.Source) = (limit.Recommended ?? "", limit.Max ?? "", limit.Quote ?? "", limit.Source ?? "");
            if (limit.Special)
            {
                wizard.SpecialCases.Add(answer);
            }
        }
        foreach (var count in (draft.OwnCounts ?? []).OfType<string?[]>().Where(count => count.Length >= 3))
        {
            string At(int index) => index < count.Length ? count[index] ?? "" : "";
            wizard.OwnCounts.Add(new WizardMeasure
            {
                Id = At(0),
                Elements = At(1),
                Weights = At(2),
                HubsFrom = At(3),
                IfUnknown = At(4),
                Usb2Metres = At(5),
                Usb3Metres = At(6),
            });
        }
        var counts = draft.Counts ?? [];
        wizard.countOrder = [.. counts.OfType<string>()];
        (wizard.Chain, wizard.Tiers, wizard.Room) = (counts.Contains("chain"), counts.Contains("tiers"), counts.Contains("room"));
        (wizard.UseMeasured, wizard.UseComputer, wizard.UseChip, wizard.IfUnknown) = (draft.UseMeasured, draft.UseComputer, draft.UseChip, draft.IfUnknown ?? "at least");
        (wizard.Usb2Metres, wizard.Usb3Metres) = (draft.Usb2Metres ?? "", draft.Usb3Metres ?? "");
        foreach (var note in (draft.CableNotes ?? []).OfType<string?[]>().Where(note => note.Length == 5))
        {
            wizard.CableNotes.Add(new WizardCableNote { Type = note[0] ?? "", Bus = note[1] ?? "", Text = note[2] ?? "", Source = note[3] ?? "", Quote = note[4] ?? "" });
        }
        foreach (var model in (draft.CableModels ?? []).OfType<string?[]>().Where(model => model.Length == 10))
        {
            wizard.CableModels.Add(new WizardCableModel
            {
                Name = model[0] ?? "",
                Type = model[1] ?? "",
                Length = model[2] ?? "",
                Bus = model[3] ?? "",
                Speed = model[4] ?? "",
                Hubs = model[5] ?? "",
                Tiers = model[6] ?? "",
                Host = model[7] != "false",
                Note = model[8] ?? "",
                Source = model[9] ?? "",
            });
        }
        (wizard.Requires, wizard.Notes) = (draft.Requires ?? "", draft.Notes ?? "");
        (wizard.SignBy, wizard.SignRole, wizard.SignCompany) = (draft.SignBy ?? "", draft.SignRole ?? "", draft.SignCompany ?? "");
        wizard.SignDate = draft.SignDate ?? wizard.SignDate;
        foreach (var key in (draft.Flags ?? []).OfType<string>())
        {
            wizard.flagged.Add(key);
        }
        foreach (var (key, text) in draft.Origins ?? [])
        {
            wizard.origins[key] = text ?? "";
        }
        foreach (var (key, text) in draft.ConversionNotes ?? [])
        {
            wizard.conversionNotes[key] = text ?? "";
        }
        wizard.Rebuild();
        wizard.Current = wizard.Questions.FirstOrDefault(question => question.Key == draft.Current) ?? wizard.Questions[0];
        return wizard;
    }

    // A loaded source kept in the draft, with its entries and quotes; null when there is none or it cannot be read.
    private static GuideSource? Original(string? json)
    {
        try
        {
            return json == null ? null : JsonSerializer.Deserialize<GuideSource>(json);
        }
        catch (Exception e) when (e is JsonException or NotSupportedException or ArgumentException)
        {
            return null;
        }
    }

    private sealed record WizardDraft(
        bool? IsManufacturer, List<WizardDraftSource?>? Sources, List<string?>? Counts, List<WizardDraftLimit?>? Limits,
        bool UseMeasured, bool UseComputer, bool UseChip, string? IfUnknown, List<string?>? Flags, string? Current)
    {
        public bool ProAv { get; init; }

        public bool Own { get; init; }

        public bool? Selectable { get; init; }

        public string? Name { get; init; }

        public string? Id { get; init; }

        public string? Link { get; init; }

        public string? OperatingSystems { get; init; }

        /// <summary>A conversion's marks and notes (#432), so a kept draft still shows what came from the old file.</summary>
        public Dictionary<string, string>? Origins { get; init; }

        public Dictionary<string, string>? ConversionNotes { get; init; }

        public string? BasisSource { get; init; }

        public string? BasisQuote { get; init; }

        public List<string?[]?>? OwnCounts { get; init; }

        public string? Usb2Metres { get; init; }

        public string? Usb3Metres { get; init; }

        public List<string?[]?>? CableNotes { get; init; }

        public List<string?[]?>? CableModels { get; init; }

        public string? Requires { get; init; }

        public string? Notes { get; init; }

        public string? SignBy { get; init; }

        public string? SignRole { get; init; }

        public string? SignCompany { get; init; }

        public string? SignDate { get; init; }
    }

    private sealed record WizardDraftSource(string? Id, string? Title, string? Link, string? Pdf, string? Version, string? Author)
    {
        public string? Read { get; init; }

        /// <summary>The loaded source, as JSON, for its entries and quotes.</summary>
        public string? Original { get; init; }
    }

    private sealed record WizardDraftLimit(string? Measure, string? Recommended, string? Max, string? Quote, string? Source, string? Page)
    {
        public string? Bus { get; init; }

        public string? Devices { get; init; }

        public string? On { get; init; }

        public bool Special { get; init; }
    }
}

/// <summary>An export the wizard asks the window to save (#403): the suggested file name and the file's text.</summary>
public sealed record WizardExport(string FileName, string Yaml);
