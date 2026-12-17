using System.Globalization;
using UsbHelper.App.Resources;
using UsbHelper.App.Update;

namespace UsbHelper.App.ViewModels;

/// <summary>The About window: name, running version, the database in use, license, the icon's attribution, known quirks and the repository.</summary>
public sealed class AboutViewModel
{
    public string Name => "USB-helper";

    public string Version => AppVersion.Current;

    public string VersionText => string.Format(CultureInfo.CurrentCulture, Strings.AboutVersion, Version);

    /// <summary>Which database is in use (#290); null when the build did not record it.</summary>
    public DatabaseVersion? Database { get; init; }

    /// <summary>"Database: built in, 2026-11-18 (9c92cfe)" or "Database: updated ...".</summary>
    public string DatabaseText => Database?.Text ?? Strings.AboutDatabaseUnknown;

    /// <summary>The database marker's hover (#389): format, where it came from, the commit and the other formats.</summary>
    public string? DatabaseDetail { get; init; }

    public string License => Strings.AboutLicense;

    public string IconAttribution => Strings.AboutIconAttribution;

    /// <summary>Hub names that look wrong but come from the hub itself, such as "USB2.1 Hub" (#225).</summary>
    public string Quirks => Strings.AboutQuirks;

    /// <summary>The Store build must not link to outside payments (Store policy 10.8), so there it shows only a note.</summary>
    public bool IsStore { get; init; } = UpdateKinds.IsPackaged();

    /// <summary>Why support exists, honestly. The Store build's wording names no link.</summary>
    public string SupportNote => IsStore ? Strings.AboutSupportStoreNote : Strings.AboutSupportNote;

    /// <summary>The Sponsors page; null in the Store build, which shows no link or button.</summary>
    public Uri? SupportLink => IsStore ? null : new Uri("https://github.com/sponsors/klangche");

    public Uri Repository { get; } = new("https://github.com/klangche/USB-helper");
}
