using System.Globalization;
using Avalonia;
using Avalonia.Animation.Easings;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace UsbHelper.App;

/// <summary>
/// The status rail's one status object (owner 2026-12-25): closed, a slim capsule as tall as the open bar, so it reads as the
/// bar pushed together; the word under it turns and travels into the bar while the rail opens. It is drawn from its own width
/// alone, so it follows the rail at every frame, also when a click turns the motion around halfway.
/// </summary>
public sealed class StatusMorph : Control
{
    // The control's width in the closed rail (44) and the open one (440), inside the rail's padding and border.
    private const double ClosedWidth = 26, OpenWidth = 422;
    private const double Left = 6, CapsuleWidth = 14, TextInset = 12, TextWidth = 376, Size = 15;

    public static readonly StyledProperty<string?> WordProperty = AvaloniaProperty.Register<StatusMorph, string?>(nameof(Word));
    public static readonly StyledProperty<string?> TextProperty = AvaloniaProperty.Register<StatusMorph, string?>(nameof(Text));
    public static readonly StyledProperty<IBrush?> FillProperty = AvaloniaProperty.Register<StatusMorph, IBrush?>(nameof(Fill));

    static StatusMorph()
    {
        AffectsRender<StatusMorph>(WordProperty, TextProperty, FillProperty);
        AffectsMeasure<StatusMorph>(TextProperty, WordProperty);
        // The words are drawn, so a screen reader gets them from the name.
        TextProperty.Changed.AddClassHandler<StatusMorph>((morph, e) => AutomationProperties.SetName(morph, e.NewValue as string ?? ""));
    }

    public string? Word { get => GetValue(WordProperty); set => SetValue(WordProperty, value); }

    public string? Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }

    public IBrush? Fill { get => GetValue(FillProperty); set => SetValue(FillProperty, value); }

    // Scaled screens round the open panel a little short of 422: from here on it counts as open.
    internal const double Full = 0.99;

    /// <summary>0 closed, 1 open.</summary>
    internal static double Openness(double width) => Math.Clamp((width - ClosedWidth) / (OpenWidth - ClosedWidth), 0, 1);

    /// <summary>The capsule or bar: the same height in both, only the width changes.</summary>
    internal Rect Bar => new(Left, 0, Math.Max(CapsuleWidth - 6, Bounds.Width - (2 * Left) - (10 * Openness(Bounds.Width))), Bounds.Height);

    private FormattedText Format(string? text, FontWeight weight, IBrush brush) =>
        new(text ?? "", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(TextElement.GetFontFamily(this), FontStyle.Normal, weight), Size, brush);

    private FormattedText FullText(IBrush brush)
    {
        var full = Format(Text, FontWeight.Medium, brush);
        full.MaxTextWidth = TextWidth;
        // It starts with the word of the closed rail, set the same, so the travelling word lands right on it.
        if (Word is { Length: > 0 } word && Text?.StartsWith(word, StringComparison.Ordinal) == true)
        {
            full.SetFontWeight(FontWeight.SemiBold, 0, word.Length);
        }
        return full;
    }

    // A plain control is left out of the accessibility tree: this one is read as the text it draws.
    protected override AutomationPeer OnCreateAutomationPeer() => new TextPeer(this);

    private sealed class TextPeer(Control owner) : ControlAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;

        protected override bool IsControlElementCore() => true;

        protected override bool IsContentElementCore() => true;
    }

    protected override Size MeasureOverride(Size availableSize) => new(0, Math.Max(40, Math.Ceiling(FullText(Brushes.White).Height) + 16));

    internal static double Step(double from, double to, double value)
    {
        var x = Math.Clamp((value - from) / (to - from), 0, 1);
        return x * x * (3 - (2 * x));
    }

    public override void Render(DrawingContext context)
    {
        if (Fill is not { } fill)
        {
            return;
        }
        var open = Openness(Bounds.Width);
        var bar = Bar;
        var radius = Math.Min(bar.Width / 2, 12);
        var shape = new RoundedRect(bar, radius);
        context.DrawRectangle(fill, null, shape);

        var full = FullText(Brushes.White);
        var lineTop = (bar.Height - full.Height) / 2;

        // The rest of the sentence rides on the sheet: the moving edge uncovers it and covers it again, softly.
        var shown = Step(0.5, 0.75, open);
        if (shown > 0)
        {
            if (Word is { Length: > 0 } first && Text?.StartsWith(first, StringComparison.Ordinal) == true)
            {
                full.SetForegroundBrush(Brushes.Transparent, 0, first.Length);
            }
            using (context.PushClip(shape))
            using (context.PushOpacity(shown))
            using (open < Full ? context.PushOpacityMask(SoftEdge(bar.Right - 4, open), new Rect(Bounds.Size)) : default(DrawingContext.PushedState?))
            {
                context.DrawText(full, new Point(Left + TextInset, lineTop));
            }
        }

        // One word all the way (owner 2026-12-26): from under the capsule, reading down, to the start of the sentence.
        // The moving edge drags and pushes it, so it bends on the way and never leaves the panel.
        var letters = Letters(fill);
        var anchored = Step(0, 0.5, open);
        var (start, _) = WordPlace(bar.Height, lineTop + (letters.Height / 2), anchored);
        var places = Bend(letters.Advances, start, open, Bounds.Width - 1);
        // In its own colour outside the bar, white where it is over the bar: readable all the way.
        DrawLetters(context, letters.InColour, places, letters.Height);
        using (context.PushClip(shape))
        {
            DrawLetters(context, letters.InWhite, places, letters.Height);
        }
    }

    /// <summary>Fades what is drawn to nothing over the last stretch before <paramref name="edge"/>.</summary>
    internal static LinearGradientBrush SoftEdge(double edge, double open)
    {
        // Near the end the fade runs on past the content, so nothing pops when the mask comes off.
        edge += 30 * Step(0.8, 1, open);
        return new()
        {
            StartPoint = new RelativePoint(edge - 28, 0, RelativeUnit.Absolute),
            EndPoint = new RelativePoint(edge, 0, RelativeUnit.Absolute),
            GradientStops = { new GradientStop(Colors.White, 0), new GradientStop(Colors.Transparent, 1) },
        };
    }

    private sealed record Glyphs(string Word, IBrush Fill, FormattedText[] InColour, FormattedText[] InWhite, double[] Advances, double Height);

    private Glyphs? glyphs;

    // The word letter by letter, laid out once per word and colour: a moving frame only places them.
    private Glyphs Letters(IBrush fill)
    {
        var word = Word ?? "";
        if (glyphs is { } made && made.Word == word && made.Fill == fill)
        {
            return made;
        }
        double Width(int length) => Format(word[..length], FontWeight.SemiBold, fill).WidthIncludingTrailingWhitespace;
        FormattedText[] Each(IBrush brush) => [.. word.Select(letter => Format(letter.ToString(), FontWeight.SemiBold, brush))];
        return glyphs = new Glyphs(word, fill, Each(fill), Each(Brushes.White),
            [.. Enumerable.Range(0, word.Length).Select(i => Width(i + 1) - Width(i))], Format(word, FontWeight.SemiBold, fill).Height);
    }

    private static void DrawLetters(DrawingContext context, FormattedText[] letters, (Point At, double Angle)[] places, double height)
    {
        for (var i = 0; i < letters.Length; i++)
        {
            using (context.PushTransform(Matrix.CreateRotation(places[i].Angle) * Matrix.CreateTranslation(places[i].At.X, places[i].At.Y)))
            {
                context.DrawText(letters[i], new Point(0, -height / 2));
            }
        }
    }

    /// <summary>
    /// Where each letter stands and how it is turned. The letters follow one another: the first turns first and the rest
    /// trail behind it, and a letter that would pass <paramref name="right"/> (the panel's edge) turns down instead.
    /// </summary>
    internal static (Point At, double Angle)[] Bend(IReadOnlyList<double> advances, Point start, double open, double right)
    {
        var places = new (Point At, double Angle)[advances.Count];
        var at = start;
        for (var i = 0; i < places.Length; i++)
        {
            var lag = 0.2 * i / Math.Max(1, places.Length - 1);
            var angle = (1 - Step(lag, lag + 0.4, open)) * Math.PI / 2;
            var room = right - at.X;
            if (open < 1 && advances[i] * Math.Cos(angle) > room)
            {
                angle = Math.Acos(Math.Clamp(room / advances[i], 0, 1));
            }
            places[i] = (at, angle);
            at += new Point(Math.Cos(angle), Math.Sin(angle)) * advances[i];
        }
        return places;
    }

    /// <summary>Where the word's first letter starts and how it is turned: 0 closed (under the capsule, reading down), 1 in the bar.</summary>
    internal static (Point Start, double Angle) WordPlace(double barHeight, double lineMiddle, double turn)
    {
        var closed = new Point(Left + (CapsuleWidth / 2), barHeight + 10);
        var open = new Point(Left + TextInset, lineMiddle);
        return (closed + ((open - closed) * turn), (1 - turn) * Math.PI / 2);
    }
}

/// <summary>Goes a few pixels past the end and settles, like something with weight (the rail opening and closing).</summary>
internal sealed class SettleEasing : Easing
{
    private const double Overshoot = 0.6;

    public override double Ease(double progress)
    {
        var x = progress - 1;
        return 1 + ((Overshoot + 1) * x * x * x) + (Overshoot * x * x);
    }
}
