using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using UsbHelper.App.Resources;
using UsbHelper.Core.Detection;

namespace UsbHelper.App;

/// <summary>What a camera or audio device does, as an icon. Sound: audio whose direction is not known.</summary>
public enum KindGlyph
{
    Camera,
    Microphone,
    Speaker,
    Sound,
    /// <summary>Not a device: the stop sign under the philosophy's general line.</summary>
    Stop,
    /// <summary>The filled stop sign under the philosophy's hard max, so it is not taken for the recommended line's.</summary>
    StopFilled,
}

public static class KindGlyphs
{
    /// <summary>The side of the square the paths are drawn on.</summary>
    public const double Grid = 24;

    /// <summary>The line's width on that square.</summary>
    public const double Stroke = 2;

    /// <summary>The app's own line drawings, as SVG path data: the window and the PDF draw the same ones.</summary>
    public static string Path(KindGlyph glyph) => glyph switch
    {
        KindGlyph.Camera => "M4.5 6.5H13.5A2 2 0 0 1 15.5 8.5V15.5A2 2 0 0 1 13.5 17.5H4.5A2 2 0 0 1 2.5 15.5V8.5A2 2 0 0 1 4.5 6.5Z M15.5 10.5L21.5 7V17L15.5 13.5",
        KindGlyph.Microphone => "M12 2.5A3.5 3.5 0 0 1 15.5 6V11A3.5 3.5 0 0 1 8.5 11V6A3.5 3.5 0 0 1 12 2.5Z M5 11A7 7 0 0 0 19 11 M12 18V22",
        KindGlyph.Speaker => "M3 9H7L13 4V20L7 15H3Z M16.5 9A4.5 4.5 0 0 1 16.5 15 M19 6.5A8 8 0 0 1 19 17.5",
        KindGlyph.Stop => "M8.5 3H15.5L21 8.5V15.5L15.5 21H8.5L3 15.5V8.5Z M8.5 12H15.5",
        KindGlyph.StopFilled => "M8 2H16L22 8V16L16 22H8L2 16V8Z M7 10.5H17V13.5H7Z", // filled, the bar a hole
        _ => "M4 10V14 M8 7V17 M12 4V20 M16 7V17 M20 10V14",
    };

    public static string Word(KindGlyph glyph) => glyph switch
    {
        KindGlyph.Camera => Strings.KindWordCamera,
        KindGlyph.Microphone => Strings.KindWordMicrophone,
        KindGlyph.Speaker => Strings.KindWordSpeaker,
        _ => Strings.KindWordAudio,
    };

    /// <summary>"Camera, Microphone": the icons in words, for tooltips and screen readers.</summary>
    public static string Words(IEnumerable<KindGlyph> glyphs) => string.Join(", ", glyphs.Select(Word));

    /// <summary>The icons of a device; the direction is only shown when the device says it.</summary>
    public static IReadOnlyList<KindGlyph> For(UsbDeviceKind? kind, AudioDirections? audio)
    {
        var glyphs = new List<KindGlyph>();
        if (kind is UsbDeviceKind.Camera or UsbDeviceKind.CameraAndAudio)
        {
            glyphs.Add(KindGlyph.Camera);
        }
        if (kind is UsbDeviceKind.Audio or UsbDeviceKind.CameraAndAudio)
        {
            if (audio?.HasFlag(AudioDirections.Input) == true)
            {
                glyphs.Add(KindGlyph.Microphone);
            }
            if (audio?.HasFlag(AudioDirections.Output) == true)
            {
                glyphs.Add(KindGlyph.Speaker);
            }
            if (audio is null or AudioDirections.None)
            {
                glyphs.Add(KindGlyph.Sound);
            }
        }
        return glyphs;
    }

    /// <summary>The icons over a limit line tagged C (camera), A (audio) or M (both); none for other tags.</summary>
    public static IReadOnlyList<KindGlyph> ForTag(string? tag) => tag switch
    {
        "C" => [KindGlyph.Camera],
        "A" => [KindGlyph.Microphone, KindGlyph.Speaker],
        "M" => [KindGlyph.Camera, KindGlyph.Microphone, KindGlyph.Speaker],
        _ => [],
    };

    /// <summary>Whether a line is the philosophy's general one: every device (no tag), or its own max ("X").</summary>
    public static bool IsGeneral(string? tag) => tag is null or "X";

    /// <summary>What stands on a limit line under its number, top to bottom: its devices' icons, or the general line's stop sign, filled for the hard max.</summary>
    public static IReadOnlyList<KindGlyph> Marks(string? tag) => tag switch
    {
        null => [KindGlyph.Stop],
        "X" => [KindGlyph.StopFilled],
        _ => ForTag(tag),
    };

    public static bool IsStop(KindGlyph glyph) => glyph is KindGlyph.Stop or KindGlyph.StopFilled;

    /// <summary>Filled, not stroked.</summary>
    public static bool IsFilled(KindGlyph glyph) => glyph == KindGlyph.StopFilled;

    internal static void Draw(DrawingContext context, KindGlyph glyph, IBrush brush, Point at, double size)
    {
        using (context.PushTransform(Matrix.CreateScale(size / Grid, size / Grid) * Matrix.CreateTranslation(at.X, at.Y)))
        {
            var filled = IsFilled(glyph);
            context.DrawGeometry(filled ? brush : null, filled ? null : new Pen(brush, Stroke, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round),
                Geometry.Parse(Path(glyph)));
        }
    }
}

/// <summary>A tree row's icons side by side, in the text's colour.</summary>
public sealed class KindIconRow : Control
{
    private const double Size = 14;
    private const double Gap = 4;

    public static readonly StyledProperty<IReadOnlyList<KindGlyph>?> GlyphsProperty = AvaloniaProperty.Register<KindIconRow, IReadOnlyList<KindGlyph>?>(nameof(Glyphs));

    static KindIconRow()
    {
        AffectsMeasure<KindIconRow>(GlyphsProperty);
        AffectsRender<KindIconRow>(GlyphsProperty, TextElement.ForegroundProperty);
    }

    public IReadOnlyList<KindGlyph>? Glyphs { get => GetValue(GlyphsProperty); set => SetValue(GlyphsProperty, value); }

    protected override Size MeasureOverride(Size availableSize) =>
        Glyphs is { Count: > 0 } glyphs ? new(glyphs.Count * (Size + Gap) - Gap, Size) : default;

    public override void Render(DrawingContext context)
    {
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size)); // The gaps also show the tooltip.
        var brush = GetValue(TextElement.ForegroundProperty) ?? Brushes.Gray;
        for (var i = 0; i < (Glyphs?.Count ?? 0); i++)
        {
            KindGlyphs.Draw(context, Glyphs![i], brush, new Point(i * (Size + Gap), 0), Size);
        }
    }
}
