using System.Globalization;
using UsbHelper.App.Licensing;
using UsbHelper.App.Resources;
using UsbHelper.App.Settings;
using UsbHelper.App.Themes;
using UsbHelper.Core.Diagnostics;

namespace UsbHelper.App.ViewModels;

/// <summary>
/// The settings (#126), shown in the settings window and read by the update check and the profile lists. Every change
/// is written to settings.json at once; a failed write is logged and the setting still applies until the app closes.
/// </summary>
public sealed class SettingsViewModel : ObservableObject
{
    private readonly SettingsFile? file;
    private readonly EventLog? log;
    private readonly CompanyLogo? logo;
    private readonly ThemeLogos? themes;
    private double? luminance;
    private bool luminanceRead;
    private IEntitlements? entitlements;
    private AppSettings current;
    private string? logoMessage;
    private string? iconMessage;

    /// <summary>Default settings kept in memory only, for tests and for a model without a file.</summary>
    public SettingsViewModel()
        : this(null, null, new AppSettings(), null)
    {
    }

    private SettingsViewModel(SettingsFile? file, EventLog? log, AppSettings current, CompanyLogo? logo)
    {
        this.file = file;
        this.log = log;
        this.current = current;
        this.logo = logo;
        themes = logo == null ? null : ThemeLogos.Next(logo);
        ThemeOffers = [new ThemeLogoViewModel(this, LogoTheme.Light), new ThemeLogoViewModel(this, LogoTheme.Dark)];
        OwnIcon = file == null ? null : new OwnIcon(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(file.Path)!, "icon"));
        CustomGuide = new CustomGuideFile(file == null ? null
            : System.IO.Path.Combine(System.IO.Path.GetDirectoryName(file.Path)!, Core.Database.CustomGuide.FileName));
    }

    /// <summary>
    /// The settings in <paramref name="file"/>, or the defaults; see <see cref="SettingsFile.Load"/>. The company logo is
    /// kept in the branding folder next to the file; a logo from before the crop tool is upgraded here (#241).
    /// </summary>
    public static SettingsViewModel Load(SettingsFile file, EventLog log)
    {
        var logo = new CompanyLogo(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(file.Path)!, "branding"));
        logo.Upgrade();
        return new(file, log, file.Load(log), logo);
    }

    /// <summary>
    /// Unlocks branding and beta updates (#246) while <paramref name="unlock"/> has <see cref="Feature.Pro"/>, and follows
    /// its changes. Called once by <see cref="MainViewModel"/>: the entitlements read the unlock code from these settings,
    /// so they cannot be given to <see cref="Load"/>. Until then both are locked.
    /// </summary>
    public void Gate(IEntitlements unlock)
    {
        entitlements = unlock;
        unlock.Changed += (_, _) =>
        {
            OnPropertyChanged(nameof(BrandingUnlocked));
            OnPropertyChanged(nameof(Branding));
            foreach (var offer in ThemeOffers)
            {
                offer.Changed();
            }
            OnPropertyChanged(nameof(BetasUnlocked));
            OnPropertyChanged(nameof(BetasOffered));
            OnPropertyChanged(nameof(ThemeNames));
            OnPropertyChanged(nameof(ThemeIndex));
            OnPropertyChanged(nameof(ActiveTheme));
        };
    }

    /// <summary>
    /// False until an unlock code gives <see cref="Feature.Pro"/>. While locked the name and logo cannot be changed, but
    /// the stored ones are kept and come back on unlock.
    /// </summary>
    public bool BrandingUnlocked => entitlements?.IsUnlocked(Feature.Pro) == true;

    /// <summary>Where the settings are saved, shown in the settings window; null when they are kept in memory only.</summary>
    public string? FilePath => file?.Path;

    public bool CheckForUpdatesAtStart
    {
        get => current.CheckForUpdatesAtStart;
        set => Change(current with { CheckForUpdatesAtStart = value }, Strings.SettingsCheckForUpdates, OnOff(value));
    }

    /// <summary>Newer database files are downloaded at start (#290).</summary>
    public bool DownloadDatabaseUpdates
    {
        get => current.DownloadDatabaseUpdates;
        set => Change(current with { DownloadDatabaseUpdates = value }, Strings.SettingsDownloadDatabase, OnOff(value));
    }

    /// <summary>
    /// False in the Store app (#721), which the Store updates: the update settings are hidden. Stored choices are kept.
    /// </summary>
    public bool AppUpdates { get; set; } = true;

    /// <summary>The stored choice; it is kept while locked and used again on unlock (#246).</summary>
    public bool OfferBetas
    {
        get => current.OfferBetas;
        set => Change(current with { OfferBetas = value }, Strings.SettingsOfferBetas, OnOff(value));
    }

    /// <summary>False until an unlock code (or a free-unlock build) gives <see cref="Feature.Pro"/>: only stable releases are offered (#246).</summary>
    public bool BetasUnlocked => entitlements?.IsUnlocked(Feature.Pro) == true;

    /// <summary>
    /// Whether the update check offers betas: <see cref="OfferBetas"/> while <see cref="BetasUnlocked"/>. The settings
    /// checkbox shows this, so it is unticked while locked; setting it changes the stored choice only while unlocked.
    /// </summary>
    public bool BetasOffered
    {
        get => BetasUnlocked && OfferBetas;
        set
        {
            if (BetasUnlocked)
            {
                OfferBetas = value;
            }
        }
    }

    /// <summary>See <see cref="AppSettings.Usage"/>.</summary>
    public string? Usage
    {
        get => current.Usage;
        set => Change(current with { Usage = value });
    }

    /// <summary>Light, dark, or follow the operating system (default).</summary>
    public string ColorMode => current.ColorMode is "Light" or "Dark" ? current.ColorMode : "System";

    public bool FollowsSystem { get => ColorMode == "System"; set => SetColorMode(value, "System"); }

    public bool IsLightMode { get => ColorMode == "Light"; set => SetColorMode(value, "Light"); }

    public bool IsDarkMode { get => ColorMode == "Dark"; set => SetColorMode(value, "Dark"); }

    private void SetColorMode(bool chosen, string mode)
    {
        if (chosen)
        {
            Change(current with { ColorMode = mode }, "Colour mode", mode);
        }
    }

    /// <summary>The user's own icon picture, next to settings.json; null when the settings are kept in memory only.</summary>
    public OwnIcon? OwnIcon { get; }

    /// <summary>The icon in use: "Standard", "Text" or "Own"; "Own" without a picture is the standard one.</summary>
    public string AppIcon => current.AppIcon switch
    {
        "Text" => "Text",
        "Own" when HasOwnIcon => "Own",
        _ => "Standard",
    };

    public bool IsStandardIcon => AppIcon == "Standard";

    public bool IsTextIcon => AppIcon == "Text";

    public bool IsOwnIcon => AppIcon == "Own";

    public bool HasOwnIcon => OwnIcon?.Path is { } path && File.Exists(path);

    /// <summary>The user's picture as PNG, for its tile; null when there is none.</summary>
    public byte[]? OwnIconPreview => OwnIcon?.Read();

    /// <summary>Why the last picture was refused; null when it was taken.</summary>
    public string? IconMessage => iconMessage;

    /// <summary>Says where the icon shows. The Store app gets no promise about the taskbar, which may use the package's own.</summary>
    public string IconNote => AppUpdates ? Strings.SettingsIconNote : Strings.SettingsIconNoteStore;

    public void ChooseIcon(string icon)
    {
        iconMessage = null;
        Change(current with { AppIcon = icon }, Strings.SettingsIcon, icon);
        IconChanged();
    }

    /// <summary>Makes a copy of the picture at <paramref name="source"/> the icon; a refused one changes nothing and says why.</summary>
    public void ImportIcon(string source) => ChangeOwnIcon(() => OwnIcon?.Import(source), "Own");

    /// <summary>Deletes the user's picture and goes back to the standard icon.</summary>
    public void RemoveIcon() => ChangeOwnIcon(() => OwnIcon?.Remove(), "Standard");

    private void ChangeOwnIcon(Action change, string then)
    {
        try
        {
            change();
            iconMessage = null;
            Change(current with { AppIcon = then }, Strings.SettingsIcon, then);
        }
        catch (InvalidDataException e)
        {
            iconMessage = e.Message;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log?.Add($"The own icon could not be changed: {e.Message}");
            iconMessage = string.Format(CultureInfo.CurrentCulture, Strings.IconNotSaved, e.Message);
        }
        IconChanged();
    }

    // AppIcon is raised also when the choice stays "Own" and only the picture is new.
    private void IconChanged()
    {
        foreach (var name in new[] { nameof(IsStandardIcon), nameof(IsTextIcon), nameof(IsOwnIcon), nameof(HasOwnIcon),
            nameof(OwnIconPreview), nameof(IconMessage), nameof(AppIcon) })
        {
            OnPropertyChanged(name);
        }
    }

    public string CloseAction => current.CloseAction is "Close" or "Minimize" ? current.CloseAction : "Ask";

    public bool AsksOnClose { get => CloseAction == "Ask"; set => SetCloseAction(value, "Ask"); }

    public bool ClosesOnClose { get => CloseAction == "Close"; set => SetCloseAction(value, "Close"); }

    public bool MinimizesOnClose { get => CloseAction == "Minimize"; set => SetCloseAction(value, "Minimize"); }

    private void SetCloseAction(bool chosen, string action)
    {
        if (chosen)
        {
            Change(current with { CloseAction = action }, "When closing the window", action);
        }
    }

    /// <summary>Turning it off forgets the kept profiles; the main window keeps the current ones when it is turned on.</summary>
    public bool RememberCheckedProfiles
    {
        get => current.RememberCheckedProfiles;
        set => Change(value ? current with { RememberCheckedProfiles = true }
            : current with { RememberCheckedProfiles = false, CheckedOperatingSystems = [], CheckedComputers = [] },
            Strings.SettingsRememberProfiles, OnOff(value));
    }

    private IReadOnlyList<AppTheme> OfferedThemes => AppTheme.Offered(DesignTester.Allows(entitlements?.LicensedTo));

    /// <summary>The theme in use (#755): the saved one while this licence may use it, else the default.</summary>
    public AppTheme ActiveTheme => forceDesign ? AppTheme.Design : AppTheme.Resolve(current.Theme, DesignTester.Allows(entitlements?.LicensedTo));

    private bool forceDesign;

    /// <summary>Shows the new design whatever the saved theme or licence; only the CI screenshots (<c>--design</c>) set it.</summary>
    public void ForceDesign()
    {
        forceDesign = true;
        OnPropertyChanged(nameof(ActiveTheme));
    }

    /// <summary>The names in the settings window's theme list.</summary>
    public IReadOnlyList<string> ThemeNames => [.. OfferedThemes.Select(theme => theme.Name)];

    /// <summary><see cref="ActiveTheme"/> as its place in <see cref="ThemeNames"/>.</summary>
    public int ThemeIndex
    {
        get => Math.Max(0, OfferedThemes.ToList().FindIndex(theme => theme.Id == ActiveTheme.Id));
        set
        {
            if (value >= 0 && value < OfferedThemes.Count)
            {
                Change(current with { Theme = OfferedThemes[value].Id }, Strings.SettingsTheme, OfferedThemes[value].Name);
            }
        }
    }

    public IReadOnlyList<string> CheckedOperatingSystems => current.CheckedOperatingSystems;

    /// <summary>The user's own guide, custom.yaml next to settings.json (#300); in memory only when the settings are.</summary>
    public CustomGuideFile CustomGuide { get; }

    /// <summary>The guide picked when the app closed, by id; null for USB-Helper's. Always kept (owner 2026-11-17).</summary>
    public string? CheckedGuide => current.CheckedGuide;

    /// <summary>Trimmed when it is set; empty means none.</summary>
    public string CompanyName
    {
        get => current.CompanyName;
        set => Change(current with { CompanyName = value.Trim() }, Strings.SettingsCompanyName,
            value.Trim() is { Length: > 0 } name ? name : Strings.SettingNone);
    }

    /// <summary>The company name and logo for reports, or null when branding is locked or empty; see <see cref="Settings.Branding"/>.</summary>
    public Branding? Branding => Settings.Branding.Read(current.CompanyName, logo, BrandingUnlocked, themes, Luminance);

    /// <summary>
    /// The logo on the light and on the dark background (#340, #399), in that order: shown side by side once a logo is
    /// uploaded, each with its invert and upload, and a hint where the logo is hard to see.
    /// </summary>
    public IReadOnlyList<ThemeLogoViewModel> ThemeOffers { get; }

    /// <summary>The offer for <paramref name="theme"/>.</summary>
    public ThemeLogoViewModel ThemeOffer(LogoTheme theme) => ThemeOffers[theme == LogoTheme.Light ? 0 : 1];

    // The uploaded logo's luminance, read once per logo.
    private double? Luminance()
    {
        if (!luminanceRead)
        {
            luminance = logo?.Original == null ? null : LogoContrast.Luminance(logo.Png(128));
            luminanceRead = true;
        }
        return luminance;
    }

    /// <summary>
    /// Makes <paramref name="path"/> the logo of <paramref name="theme"/> (#340), cropped as <paramref name="crop"/> says;
    /// a refused or failed import keeps the old one and says why.
    /// </summary>
    public void ImportThemeLogo(LogoTheme theme, string path, LogoCrop? crop = null) =>
        ChangeThemeLogo(theme, () => themes?.For(theme).Import(path, crop));

    /// <summary>The uploaded logo inverted (RGB inverted, alpha kept) as PNG, to preview before it is kept; null when there is none.</summary>
    public byte[]? InvertedLogo() => logo?.Original == null ? null : LogoContrast.Inverted(logo.Png(512));

    /// <summary>Saves <paramref name="png"/>, from <see cref="InvertedLogo"/>, as the logo of <paramref name="theme"/>.</summary>
    public void KeepInverted(LogoTheme theme, byte[] png)
    {
        var temporary = Path.Combine(Path.GetTempPath(), $"usbhelper-inverted-{Guid.NewGuid():N}.png");
        try
        {
            ChangeThemeLogo(theme, () =>
            {
                File.WriteAllBytes(temporary, png);
                themes?.For(theme).Import(temporary);
            });
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    /// <summary>
    /// Keeps every inverted copy still previewed (#360): closing Settings after "Invert for dark mode" (or light) keeps the copy shown, as
    /// "Keep" would; only "Cancel" discards it.
    /// </summary>
    public void KeepPreviewedLogos()
    {
        foreach (var offer in ThemeOffers.Where(offer => offer.Previewing))
        {
            offer.KeepInverted();
        }
    }

    /// <summary>Removes the logo of <paramref name="theme"/>; that theme goes back to the uploaded logo or the company name.</summary>
    public void RemoveThemeLogo(LogoTheme theme) => ChangeThemeLogo(theme, () => themes?.For(theme).Remove());

    private void ChangeThemeLogo(LogoTheme theme, Action change)
    {
        var offer = ThemeOffer(theme);
        try
        {
            change();
            offer.Message = null;
        }
        catch (InvalidDataException e)
        {
            offer.Message = e.Message;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log?.Add($"Company logo in {themes!.For(theme).Folder} could not be changed: {e.Message}");
            offer.Message = string.Format(CultureInfo.CurrentCulture, Strings.LogoNotSaved, e.Message);
        }
        LogoChanged();
    }

    // The theme logos are made from the uploaded one, so they go with it.
    private void RemoveThemeLogos()
    {
        themes?.Light.Remove();
        themes?.Dark.Remove();
    }

    private void LogoChanged()
    {
        luminanceRead = false;
        foreach (var offer in ThemeOffers)
        {
            offer.Changed();
        }
        OnPropertyChanged(nameof(LogoPreview));
        OnPropertyChanged(nameof(Branding));
    }

    /// <summary>The logo 128 pixels high for the settings window, or null when there is no logo.</summary>
    public string? LogoPreview => logo?.Original == null ? null : logo.Png(128);

    /// <summary>Why the last chosen image was not used, or null.</summary>
    public string? LogoMessage
    {
        get => logoMessage;
        private set => SetField(ref logoMessage, value);
    }

    /// <summary>
    /// Makes <paramref name="path"/> the logo, cropped as <paramref name="crop"/> says or else the whole image; a refused
    /// or failed import keeps the old one and says why.
    /// </summary>
    public void ImportLogo(string path, LogoCrop? crop = null) => ChangeLogo(() => logo?.Import(path, crop));

    /// <summary>The crop window for a new image, starting with the whole image; null, and a message, when it cannot be used.</summary>
    public LogoCropViewModel? StartCrop(string path)
    {
        try
        {
            var (png, aspect) = CompanyLogo.Preview(path);
            LogoMessage = null;
            return new LogoCropViewModel(png, aspect, LogoCrop.Contain(aspect, 1));
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            LogoMessage = e.Message;
        }
        return null;
    }

    /// <summary>The crop window for the current logo at its saved crop; null when there is no logo or it cannot be read.</summary>
    public LogoCropViewModel? AdjustCrop()
    {
        if (logo?.Original is not { } original || StartCrop(original) is not { } crop)
        {
            return null;
        }
        return logo.Crop is { } saved ? new LogoCropViewModel(crop.Png, crop.Aspect, saved) : crop;
    }

    /// <summary>Crops the current logo again; a failed write keeps the old one and says why.</summary>
    public void Recrop(LogoCrop crop) => ChangeLogo(() => logo?.Recrop(crop));

    public void RemoveLogo() => ChangeLogo(() => logo?.Remove());

    private void ChangeLogo(Action change)
    {
        try
        {
            change();
            LogoMessage = null;
            RemoveThemeLogos();
        }
        catch (InvalidDataException e)
        {
            LogoMessage = e.Message;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log?.Add($"Company logo in {logo!.Folder} could not be changed: {e.Message}");
            LogoMessage = string.Format(CultureInfo.CurrentCulture, Strings.LogoNotSaved, e.Message);
        }
        LogoChanged();
    }

    /// <summary>
    /// The operating systems checked now, by id; kept only while <see cref="RememberCheckedProfiles"/> is on. Computers
    /// are never kept: none is checked at start (#286). The guide is kept by <see cref="PickedGuide"/>.
    /// </summary>
    public void CheckedProfiles(IReadOnlyList<string> operatingSystems)
    {
        if (current.RememberCheckedProfiles)
        {
            Change(current with { CheckedOperatingSystems = operatingSystems, CheckedComputers = [] });
        }
    }

    /// <summary>The one-time offer to convert an old custom.yaml (#432) was shown; it is not shown again.</summary>
    public bool CustomConversionOffered => current.CustomConversionOffered;

    /// <summary>Keeps that the conversion offer was shown, whatever the answer.</summary>
    public void ConversionOffered() => Change(current with { CustomConversionOffered = true });

    /// <summary>Keeps the picked guide's id, null for USB-Helper's, whatever <see cref="RememberCheckedProfiles"/> says.</summary>
    public void PickedGuide(string? guide) => Change(current with { CheckedGuide = guide });

    public string? LicenceEmail => current.LicenceEmail;

    public string? LicenceCode => current.LicenceCode;

    /// <summary>Saves the unlock code pair, or forgets it with nulls; only <see cref="Licensing.CodeEntitlements"/> calls this.</summary>
    public void Licence(string? email, string? code) => Change(current with { LicenceEmail = email, LicenceCode = code });

    public bool StoreProOwned => current.StoreProOwned;

    /// <summary>Saves that the Store add-on is owned (#724), for good; only <see cref="Licensing.CodeEntitlements"/> calls this.</summary>
    public void StoreProBought() => Change(current with { StoreProOwned = true });

    /// <summary>Called with each setting the user changes here, for the log and the aliveness strip (#714); set by the main view model.</summary>
    public Action<string>? Did { get; set; }

    private static string OnOff(bool value) => value ? Strings.SettingOn : Strings.SettingOff;

    // A change made in the settings window (#714): saved as any change, and reported as "Setting changed: <label>, <value>".
    private void Change(AppSettings changed, string label, string value)
    {
        if (Same(changed, current))
        {
            return;
        }
        Change(changed);
        Did?.Invoke(string.Format(CultureInfo.CurrentCulture, Strings.DidSetting, label.TrimEnd(':'), value));
    }

    private void Change(AppSettings changed)
    {
        if (Same(changed, current))
        {
            return;
        }
        var before = current;
        current = changed;
        try
        {
            file?.Save(current);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log?.Add($"Settings could not be saved to {file!.Path}: {e.Message}");
        }
        if (before.ColorMode != current.ColorMode)
        {
            OnPropertyChanged(nameof(ColorMode));
            OnPropertyChanged(nameof(FollowsSystem));
            OnPropertyChanged(nameof(IsLightMode));
            OnPropertyChanged(nameof(IsDarkMode));
        }
        if (before.CloseAction != current.CloseAction)
        {
            OnPropertyChanged(nameof(CloseAction));
            OnPropertyChanged(nameof(AsksOnClose));
            OnPropertyChanged(nameof(ClosesOnClose));
            OnPropertyChanged(nameof(MinimizesOnClose));
        }
        if (before.CheckForUpdatesAtStart != current.CheckForUpdatesAtStart)
        {
            OnPropertyChanged(nameof(CheckForUpdatesAtStart));
        }
        if (before.DownloadDatabaseUpdates != current.DownloadDatabaseUpdates)
        {
            OnPropertyChanged(nameof(DownloadDatabaseUpdates));
        }
        if (before.OfferBetas != current.OfferBetas)
        {
            OnPropertyChanged(nameof(OfferBetas));
            OnPropertyChanged(nameof(BetasOffered));
        }
        if (before.RememberCheckedProfiles != current.RememberCheckedProfiles)
        {
            OnPropertyChanged(nameof(RememberCheckedProfiles));
        }
        if (before.Theme != current.Theme)
        {
            OnPropertyChanged(nameof(ThemeIndex));
            OnPropertyChanged(nameof(ActiveTheme));
        }
        if (before.CompanyName != current.CompanyName)
        {
            OnPropertyChanged(nameof(CompanyName));
        }
    }

    // The lists are compared by content, so an unchanged choice writes nothing.
    internal static bool Same(AppSettings a, AppSettings b) =>
        a.CheckForUpdatesAtStart == b.CheckForUpdatesAtStart && a.DownloadDatabaseUpdates == b.DownloadDatabaseUpdates && a.OfferBetas == b.OfferBetas
        && a.RememberCheckedProfiles == b.RememberCheckedProfiles && a.CompanyName == b.CompanyName
        && a.LicenceEmail == b.LicenceEmail && a.LicenceCode == b.LicenceCode && a.StoreProOwned == b.StoreProOwned
        && a.CheckedOperatingSystems.SequenceEqual(b.CheckedOperatingSystems) && a.CheckedComputers.SequenceEqual(b.CheckedComputers)
        && a.CheckedGuide == b.CheckedGuide && a.CustomConversionOffered == b.CustomConversionOffered
        && a.Theme == b.Theme && a.ColorMode == b.ColorMode
        && a.CloseAction == b.CloseAction && a.Usage == b.Usage && a.AppIcon == b.AppIcon;
}
