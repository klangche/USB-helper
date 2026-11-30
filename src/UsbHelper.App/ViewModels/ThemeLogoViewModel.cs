using UsbHelper.App.Resources;
using UsbHelper.App.Settings;

namespace UsbHelper.App.ViewModels;

/// <summary>
/// One theme's logo in Settings (#340, #399): a preview on that theme's background ("Dark background", "Light
/// background"), side by side with the other, always shown once a logo is uploaded. "Invert for dark mode" (or light)
/// makes an inverted copy, previewed before it is kept, or a logo can be uploaded for that theme. A theme with its own
/// logo shows it, with Remove, which goes back to the uploaded logo. A hint says when the uploaded logo is hard to see.
/// </summary>
public sealed class ThemeLogoViewModel : ObservableObject
{
    private readonly SettingsViewModel settings;
    private byte[]? invertPreview;
    private string? message;

    internal ThemeLogoViewModel(SettingsViewModel settings, LogoTheme theme)
    {
        this.settings = settings;
        Theme = theme;
    }

    public LogoTheme Theme { get; }

    /// <summary>"This logo is hard to see on the dark theme" (or light).</summary>
    public string HardToSee => Theme == LogoTheme.Light ? Strings.LogoHardToSeeLight : Strings.LogoHardToSeeDark;

    /// <summary>"Dark background" or "Light background", over the preview.</summary>
    public string Title => Theme == LogoTheme.Light ? Strings.LogoLightBackground : Strings.LogoDarkBackground;

    /// <summary>"Invert for dark mode" (or light).</summary>
    public string InvertLabel => Theme == LogoTheme.Light ? Strings.LogoInvertLight : Strings.LogoInvertDark;

    /// <summary>The preview's background: white for the light theme, near black for the dark one, as their windows are.</summary>
    public string Background => Theme == LogoTheme.Light ? "#FFFFFF" : "#202020";

    /// <summary>True once a logo is uploaded: both previews show (#399).</summary>
    public bool Shown => settings.Branding?.LogoOriginal != null;

    /// <summary>
    /// What this theme shows, 128 pixels high: the inverted copy while it is previewed, else the theme's own logo, else the
    /// uploaded one; null without a logo.
    /// </summary>
    public object? Preview => invertPreview is { } png ? png
        : settings.Branding?.Logo(Theme)?.Pngs.GetValueOrDefault(128);

    /// <summary>"Upload a logo for the dark theme" (or light).</summary>
    public string UploadLabel => Theme == LogoTheme.Light ? Strings.LogoUploadLight : Strings.LogoUploadDark;

    /// <summary>True while the uploaded logo is too weak on this theme and the theme has no logo of its own: the hint shows.</summary>
    public bool Offered => settings.Branding?.Weak(Theme) == true && !HasOwnLogo;

    /// <summary>The theme's own logo 128 pixels high, or null when it has none.</summary>
    public string? OwnLogo => settings.Branding is { } branding && (Theme == LogoTheme.Light ? branding.Light : branding.Dark) is { } own
        ? own.Pngs.GetValueOrDefault(128)
        : null;

    /// <summary>True when the theme has its own logo: then only "Remove" is offered.</summary>
    public bool HasOwnLogo => OwnLogo != null;

    /// <summary>True when the theme has no logo of its own and no inverted copy is being previewed: the two choices show.</summary>
    public bool ShowsChoices => !HasOwnLogo && invertPreview == null;

    /// <summary>The inverted copy shown before it is kept, as PNG; null when none is being previewed.</summary>
    public byte[]? InvertPreview
    {
        get => invertPreview;
        private set
        {
            if (SetField(ref invertPreview, value))
            {
                OnPropertyChanged(nameof(Previewing));
                OnPropertyChanged(nameof(ShowsChoices));
                OnPropertyChanged(nameof(Preview));
            }
        }
    }

    /// <summary>True while an inverted copy waits for "Keep" or "Cancel".</summary>
    public bool Previewing => invertPreview != null;

    /// <summary>Why the last change was not made, or null.</summary>
    public string? Message
    {
        get => message;
        internal set => SetField(ref message, value);
    }

    /// <summary>"Invert for dark mode" (or light): makes the inverted copy and shows it; nothing is saved yet.</summary>
    public void Invert()
    {
        InvertPreview = settings.InvertedLogo();
        Message = InvertPreview == null ? Strings.LogoUnreadable : null;
    }

    /// <summary>Saves the previewed copy as this theme's logo.</summary>
    public void KeepInverted()
    {
        if (invertPreview is { } png)
        {
            InvertPreview = null;
            settings.KeepInverted(Theme, png);
        }
    }

    public void CancelInvert() => InvertPreview = null;

    public void Upload(string path, LogoCrop? crop) => settings.ImportThemeLogo(Theme, path, crop);

    public void Remove() => settings.RemoveThemeLogo(Theme);

    // The uploaded logo or a theme logo changed.
    internal void Changed()
    {
        InvertPreview = null;
        OnPropertyChanged(nameof(Shown));
        OnPropertyChanged(nameof(Preview));
        OnPropertyChanged(nameof(Offered));
        OnPropertyChanged(nameof(OwnLogo));
        OnPropertyChanged(nameof(HasOwnLogo));
        OnPropertyChanged(nameof(ShowsChoices));
    }
}
