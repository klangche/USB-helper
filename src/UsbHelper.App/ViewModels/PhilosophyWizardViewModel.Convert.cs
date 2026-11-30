using System.Globalization;
using UsbHelper.App.Resources;
using UsbHelper.Core.Database;

namespace UsbHelper.App.ViewModels;

// The one-time conversion of an old custom.yaml (#432, owner's answer A on #387): every question the old file answers is
// filled in and marked "from your old Custom"; the others are marked new. An old value that does not map exactly is
// not guessed: its question gets a note with the value and the reason, and the answer is left to the user.
public sealed partial class PhilosophyWizardViewModel
{
    private static readonly string[] OldLimits = ["tiers", "chain"];

    /// <summary>A wizard filled in from an old (v3) custom.yaml, for its conversion to a dated v4 Custom.</summary>
    public static PhilosophyWizardViewModel FromV3(Guide old, HardwareDatabase? database = null)
    {
        var wizard = new PhilosophyWizardViewModel(database) { IsManufacturer = false, Name = old.Name };
        var root = old.Root;
        void From(string key) => wizard.origins[key] = Strings.WizardFromOld;
        void Note(string key, string text) =>
            wizard.conversionNotes[key] = wizard.conversionNotes.TryGetValue(key, out var before) ? $"{before}\n{text}" : text;
        From("type");
        From("name");
        wizard.ProAv = root.Find("proav")?.Scalar is 1L;

        var counts = root.Find("count")?.Items.Select(item => item.Scalar).OfType<string>().ToList() ?? [];
        wizard.Chain = counts.Contains("chain");
        wizard.Tiers = counts.Contains("tiers");
        if (counts.Count > 0)
        {
            From("counts");
        }
        if (counts.Contains("hubs"))
        {
            Note("counts", Strings.WizardConvertHubs);
        }

        // The global limits become each count's own; the platforms' and chips' and camera_audio become special cases. In the
        // old file the most specific level replaced the one above it; now every limit that applies counts and the strictest
        // wins, so a value looser than the one it replaced, or none, has no effect any more: a note says so (#432 review).
        void Limits(ProfileValue? limits, string on, ProfileValue?[] above)
        {
            if (limits == null)
            {
                return;
            }
            var where = on.Length == 0 ? "" : $" ({on})";
            foreach (var (measure, prefix, devices) in OldLimits.Select(measure => (measure, measure, ""))
                .Concat(OldLimits.Select(measure => (measure, $"camera_audio.{measure}", "camera, audio"))))
            {
                var (recommended, max) = (Number(limits.Find($"{prefix}.recommended")), Number(limits.Find($"{prefix}.max")));
                if (recommended.Length + max.Length == 0)
                {
                    continue;
                }
                if (on.Length == 0 && devices.Length == 0)
                {
                    (wizard.Limit(measure).Recommended, wizard.Limit(measure).Max) = (recommended, max);
                    From($"limit:{measure}");
                    continue;
                }
                wizard.SpecialCases.Add(wizard.Ordered(new WizardLimit(measure) { Devices = devices, On = on, Recommended = recommended, Max = max }));
                From("special");
                foreach (var (half, value) in new[] { ("recommended", recommended), ("max", max) })
                {
                    // The strictest number of every level above: now each of them applies too.
                    var strictest = above.Select(level => Number(level?.Find($"{prefix}.{half}"))).Select(each => long.TryParse(each, out var n) ? n : (long?)null)
                        .Where(each => each != null).Min();
                    if (strictest is { } before && (value == "none" || (long.TryParse(value, out var number) && number > before)))
                    {
                        Note("special", string.Format(CultureInfo.CurrentCulture, Strings.WizardConvertLooser, prefix.Replace('_', '/'), half, value,
                            before.ToString(CultureInfo.InvariantCulture), where));
                    }
                }
            }
            if (Number(limits.Find("hubs.recommended")).Length + Number(limits.Find("hubs.max")).Length > 0)
            {
                Note("counts", string.Format(CultureInfo.CurrentCulture, Strings.WizardConvertHubLimit, where,
                    Shown(Number(limits.Find("hubs.recommended"))), Shown(Number(limits.Find("hubs.max")))));
            }
            foreach (var bus in limits.Find("buses")?.Fields.Keys ?? [])
            {
                var (recommended, max) = (Number(limits.Find($"buses.{bus}.hubs.recommended")), Number(limits.Find($"buses.{bus}.hubs.max")));
                if (recommended.Length + max.Length > 0)
                {
                    Note("special", string.Format(CultureInfo.CurrentCulture, Strings.WizardConvertBusHubs, bus, where, Shown(recommended), Shown(max)));
                }
            }
            if (limits.Find("exceeded_note")?.Scalar is string exceeded && exceeded.Trim().Length > 0)
            {
                Note("notes", string.Format(CultureInfo.CurrentCulture, Strings.WizardConvertExceeded, where, exceeded.Trim()));
            }
        }

        var global = root.Find("limits");
        Limits(global, "", []);
        foreach (var (platform, settings) in root.Find("platforms")?.Fields ?? new Dictionary<string, ProfileValue>())
        {
            Limits(settings.Find("limits"), platform, [global]);
            Mst(settings, platform);
            foreach (var (chip, chipSettings) in settings.Find("chips")?.Fields ?? new Dictionary<string, ProfileValue>())
            {
                Limits(chipSettings.Find("limits"), $"{platform}/{chip}", [settings.Find("limits"), global]);
                Mst(chipSettings, $"{platform}/{chip}");
            }
        }
        void Mst(ProfileValue settings, string on)
        {
            if (settings.Find("mst") is { Kind: not ValueKind.Null } mst)
            {
                Note("special", string.Format(CultureInfo.CurrentCulture, Strings.WizardConvertMst, on, mst.Scalar));
            }
        }

        // An empty old value fell back to USB-Helper's guide, each on its own; a v4 philosophy has no fallback.
        foreach (var measure in wizard.Counts)
        {
            var limit = wizard.Limit(measure);
            if (limit.IsEmpty)
            {
                Note($"limit:{measure}", Strings.WizardConvertFallback);
            }
            else
            {
                foreach (var half in new[] { ("recommended", limit.Recommended), ("max", limit.Max) }.Where(each => each.Item2.Length == 0).Select(each => each.Item1))
                {
                    Note($"limit:{measure}", string.Format(CultureInfo.CurrentCulture, Strings.WizardConvertFallbackHalf, half));
                }
            }
            var camera = new[] { ("recommended", Number(global?.Find($"camera_audio.{measure}.recommended"))), ("max", Number(global?.Find($"camera_audio.{measure}.max"))) };
            if (camera.All(each => each.Item2.Length == 0))
            {
                Note("special", string.Format(CultureInfo.CurrentCulture, Strings.WizardConvertCameraFallback, measure));
            }
            else
            {
                foreach (var (half, _) in camera.Where(each => each.Item2.Length == 0))
                {
                    Note("special", string.Format(CultureInfo.CurrentCulture, Strings.WizardConvertCameraFallbackHalf, half, measure));
                }
            }
        }
        if (root.Find("link")?.Scalar is string link && link.Trim().Length > 0)
        {
            Note("source", string.Format(CultureInfo.CurrentCulture, Strings.WizardConvertLink, link.Trim()));
        }
        var notes = root.Find("notes")?.Items.Select(item => item.Scalar).OfType<string>().ToList() ?? [];
        if (notes.Count > 0)
        {
            wizard.Notes = string.Join("\n\n", notes);
            From("notes");
        }
        wizard.Rebuild();
        wizard.Current = wizard.Questions[0];
        return wizard;
    }

    // A value in a note: "not set" when it was empty.
    private static string Shown(string value) => value.Length == 0 ? Strings.WizardNotSet : value;

    // An old limit value as the wizard writes it: a whole number, "none", or empty when it was not stated.
    private static string Number(ProfileValue? value) => value?.Scalar switch
    {
        long number => number.ToString(CultureInfo.InvariantCulture),
        string text when text.Trim() == "none" => "none",
        _ => "",
    };
}
