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

        // The global limits become each count's own; the platforms' and chips' and camera_audio become special cases.
        void Limits(ProfileValue? limits, string on)
        {
            if (limits == null)
            {
                return;
            }
            foreach (var measure in OldLimits.Where(measure => limits.Find(measure) != null))
            {
                var (recommended, max) = (Number(limits.Find($"{measure}.recommended")), Number(limits.Find($"{measure}.max")));
                if (recommended.Length + max.Length == 0)
                {
                    continue;
                }
                if (on.Length == 0)
                {
                    (wizard.Limit(measure).Recommended, wizard.Limit(measure).Max) = (recommended, max);
                    From($"limit:{measure}");
                }
                else
                {
                    wizard.SpecialCases.Add(wizard.Ordered(new WizardLimit(measure) { On = on, Recommended = recommended, Max = max }));
                    From("special");
                }
            }
            foreach (var measure in OldLimits)
            {
                var (recommended, max) = (Number(limits.Find($"camera_audio.{measure}.recommended")), Number(limits.Find($"camera_audio.{measure}.max")));
                if (recommended.Length + max.Length > 0)
                {
                    wizard.SpecialCases.Add(wizard.Ordered(new WizardLimit(measure) { Devices = "camera, audio", On = on, Recommended = recommended, Max = max }));
                    From("special");
                }
            }
            var where = on.Length == 0 ? "" : $" ({on})";
            if (Number(limits.Find("hubs.recommended")).Length + Number(limits.Find("hubs.max")).Length > 0)
            {
                Note("counts", string.Format(CultureInfo.CurrentCulture, Strings.WizardConvertHubLimit, where,
                    Number(limits.Find("hubs.recommended")), Number(limits.Find("hubs.max"))));
            }
            foreach (var bus in limits.Find("buses")?.Fields.Keys ?? [])
            {
                var (recommended, max) = (Number(limits.Find($"buses.{bus}.hubs.recommended")), Number(limits.Find($"buses.{bus}.hubs.max")));
                if (recommended.Length + max.Length > 0)
                {
                    Note("special", string.Format(CultureInfo.CurrentCulture, Strings.WizardConvertBusHubs, bus, where, recommended, max));
                }
            }
            if (limits.Find("exceeded_note")?.Scalar is string exceeded && exceeded.Trim().Length > 0)
            {
                Note("notes", string.Format(CultureInfo.CurrentCulture, Strings.WizardConvertExceeded, where, exceeded.Trim()));
            }
        }

        Limits(root.Find("limits"), "");
        foreach (var (platform, settings) in root.Find("platforms")?.Fields ?? new Dictionary<string, ProfileValue>())
        {
            Limits(settings.Find("limits"), platform);
            Mst(settings, platform);
            foreach (var (chip, chipSettings) in settings.Find("chips")?.Fields ?? new Dictionary<string, ProfileValue>())
            {
                Limits(chipSettings.Find("limits"), $"{platform}/{chip}");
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

        // An empty old limit fell back to USB-Helper's guide; a v4 philosophy has no fallback.
        foreach (var measure in wizard.Counts.Where(measure => wizard.Limit(measure).IsEmpty))
        {
            Note($"limit:{measure}", Strings.WizardConvertFallback);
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

    // An old limit value as the wizard writes it: a whole number, "none", or empty when it was not stated.
    private static string Number(ProfileValue? value) => value?.Scalar switch
    {
        long number => number.ToString(CultureInfo.InvariantCulture),
        string text when text.Trim() == "none" => "none",
        _ => "",
    };
}
