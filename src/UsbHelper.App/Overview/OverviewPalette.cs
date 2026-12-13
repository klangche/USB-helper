using SkiaSharp;
using UsbHelper.App.Report;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.Diagnostics;

namespace UsbHelper.App.Overview;

/// <summary>
/// The colours the visual overview is drawn in (#755). <see cref="Light"/> is the PDF's and the export's, always on white;
/// the window builds its own from the theme's resources with <see cref="FromTheme"/>, so it follows light and dark mode
/// and any design theme without a colour of its own.
/// </summary>
public sealed record OverviewPalette(
    SKColor Background, SKColor Band, SKColor CardFill, SKColor CardBorder, SKColor Ink, SKColor Muted, SKColor Accent,
    SKColor AtMaxFill, SKColor OverMaxFill, byte Shadow)
{
    public static OverviewPalette Light { get; } = new(
        SKColors.White, SKColor.Parse("#F3F5F8"), SKColors.White, SKColor.Parse("#D5DAE1"), ReportPdf.Ink, ReportPdf.Muted, ReportPdf.Accent,
        SKColor.Parse("#FFE0B2"), SKColor.Parse("#FFCDD2"), 22);

    /// <summary>
    /// A palette from the theme's page background, text and accent colours: bands, cards and lines are blends of them, so
    /// every tone follows the theme. A dark background lifts its cards above the bands instead of leaving them flat.
    /// </summary>
    public static OverviewPalette FromTheme(SKColor background, SKColor foreground, SKColor accent)
    {
        var dark = (0.299f * background.Red) + (0.587f * background.Green) + (0.114f * background.Blue) < 128;
        var orange = SKColor.Parse(StatusColors.Hex(ConnectionStatus.Orange));
        var red = SKColor.Parse(StatusColors.Hex(ConnectionStatus.Red));
        return new(background, Blend(background, foreground, dark ? 0.06f : 0.05f), Blend(background, foreground, dark ? 0.12f : 0), Blend(background, foreground, 0.2f),
            foreground, Blend(background, foreground, 0.6f), accent, Blend(background, orange, dark ? 0.35f : 0.28f), Blend(background, red, dark ? 0.35f : 0.24f),
            (byte)(dark ? 90 : 22));
    }

    internal static SKColor Blend(SKColor from, SKColor to, float amount) => new(
        (byte)(from.Red + ((to.Red - from.Red) * amount)), (byte)(from.Green + ((to.Green - from.Green) * amount)), (byte)(from.Blue + ((to.Blue - from.Blue) * amount)));
}
