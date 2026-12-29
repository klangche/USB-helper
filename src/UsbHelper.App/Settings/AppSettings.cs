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

    /// <summary>Betas are offered next to stable releases.</summary>
    public bool OfferBetas { get; set; } = true;

    /// <summary>The checked profiles are kept for the next start.</summary>
    public bool RememberCheckedProfiles { get; set; }

    /// <summary>Light or dark: "System" follows the operating system (the default), else "Light" or "Dark".</summary>
    public string ColorMode { get; set; } = "System";

    /// <summary>What closing the window does: "Ask" (the default), "Close" or "Minimize".</summary>
    public string CloseAction { get; set; } = "Ask";

    /// <summary>The look (#756), an <see cref="Themes.AppTheme"/> id; the default for an unknown id.</summary>
    public string Theme { get; set; } = Themes.AppTheme.DesignId;

    /// <summary>The id of the <see cref="BuiltInIcon"/> on the window and taskbar or Dock.</summary>
    public string AppIcon { get; set; } = "Standard";

    /// <summary>Platform profile ids checked when the app closed; kept only while <see cref="RememberCheckedProfiles"/> is on.</summary>
    public IReadOnlyList<string> CheckedOperatingSystems { get; set; } = [];

    /// <summary>
    /// Computer profile ids from versions before #286; no longer written or read: computers are never checked at start.
    /// </summary>
    public IReadOnlyList<string> CheckedComputers { get; set; } = [];

    public const string PersonalUsage = "Personal";

    public const string ProAvUsage = "ProAv";

    public const string MixedUsage = "Mixed";

    /// <summary>
    /// How the app is used, chosen in the welcome popup: <see cref="PersonalUsage"/> starts with only this computer,
    /// measured; <see cref="ProAvUsage"/> with the Windows and Mac systems a guest usually brings;
    /// <see cref="MixedUsage"/> with this computer measured and every
    /// Windows Intel, Windows AMD and Mac system. Null until chosen.
    /// </summary>
    public string? Usage { get; set; }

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

    /// <summary>Pro was taken with the free button outside the Store: kept for good, also once Pro has a price.</summary>
    public bool FreeProOwned { get; set; }

    /// <summary>The person allowed the camera in the app's own question (the installed Windows app only).</summary>
    public bool CameraAllowed { get; set; }

    /// <summary>As <see cref="CameraAllowed"/>, for the microphone.</summary>
    public bool MicrophoneAllowed { get; set; }
}

// Compiled serializer: camelCase names, indented so the file can be read by hand.
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, WriteIndented = true)]
[JsonSerializable(typeof(AppSettings))]
internal sealed partial class SettingsJson : JsonSerializerContext;
