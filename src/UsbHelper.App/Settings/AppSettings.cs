using System.Text.Json;
using System.Text.Json.Serialization;

namespace UsbHelper.App.Settings;

/// <summary>
/// What settings.json holds (#126). A setting missing from the file keeps its default. The setters are public rather than
/// init-only: the compiled serializer gives a missing init-only property its type's default (false), not the one here.
/// </summary>
public sealed record AppSettings
{
    public bool CheckForUpdatesAtStart { get; set; } = true;

    /// <summary>Newer database files are downloaded from the database branch at start (#290).</summary>
    public bool DownloadDatabaseUpdates { get; set; } = true;

    /// <summary>After a run that ended abnormally, the next start offers to report it; nothing is sent without a click.</summary>
    public bool OfferCrashReport { get; set; } = true;

    /// <summary>Betas are offered next to stable releases.</summary>
    public bool OfferBetas { get; set; } = true;

    /// <summary>The checked profiles are kept for the next start.</summary>
    public bool RememberCheckedProfiles { get; set; }

    /// <summary>The visual overview's layout (#695), an <see cref="Overview.OverviewLayoutKind"/> name, for the window, the PDF and the export.</summary>
    public string OverviewLayout { get; set; } = nameof(Overview.OverviewLayoutKind.TopToBottom);

    /// <summary>The PDF report has a page with the visual overview (#695).</summary>
    public bool OverviewInPdf { get; set; } = true;

    /// <summary>The export popup ticks the visual overview (overview.png) at first (#695).</summary>
    public bool OverviewInExport { get; set; }

    /// <summary>The look (#756), an <see cref="Themes.AppTheme"/> id; the default for an unknown id.</summary>
    public string Theme { get; set; } = Themes.AppTheme.DesignId;

    /// <summary>Platform profile ids checked when the app closed; kept only while <see cref="RememberCheckedProfiles"/> is on.</summary>
    public IReadOnlyList<string> CheckedOperatingSystems { get; set; } = [];

    /// <summary>The Tests sources the person allowed ("camera", "microphone", "speaker"), so each is asked once (#959).</summary>
    public IReadOnlyList<string> AvConsent { get; set; } = [];

    /// <summary>
    /// Computer profile ids from versions before #286; no longer written or read: computers are never checked at start.
    /// </summary>
    public IReadOnlyList<string> CheckedComputers { get; set; } = [];

    /// <summary>The picked guide's id (#286), as <see cref="CheckedOperatingSystems"/>; null for USB-Helper's.</summary>
    public string? CheckedGuide { get; set; }

    /// <summary>The one-time offer to convert an old custom.yaml in the philosophy wizard was shown (#432).</summary>
    public bool CustomConversionOffered { get; set; }

    /// <summary>Shown on reports (#228); trimmed, and empty means none.</summary>
    public string CompanyName { get; set; } = "";

    /// <summary>The email of the unlock code (#234); null while locked.</summary>
    public string? LicenceEmail { get; set; }

    /// <summary>The unlock code as entered; checked against <see cref="LicenceEmail"/> at every start.</summary>
    public string? LicenceCode { get; set; }

    /// <summary>
    /// The Store said this user owns the add-on "USB-Helper Pro" (#724): Pro stays unlocked at every start without asking
    /// the Store again (owner: purchased is purchased).
    /// </summary>
    public bool StoreProOwned { get; set; }
}

// Compiled serializer: camelCase names, indented so the file can be read by hand.
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, WriteIndented = true)]
[JsonSerializable(typeof(AppSettings))]
internal sealed partial class SettingsJson : JsonSerializerContext;
