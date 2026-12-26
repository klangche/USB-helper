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

    /// <summary>Which way the rail is going: opening, the words come in only at the end, where they no longer move.</summary>
    internal bool Opening { get; set; }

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

    private static double Step(double from, double to, double value)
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

        // The rest of the sentence comes in around the word, which the travelling one below draws.
        var full = FullText(Brushes.White);
        var lineTop = (bar.Height - full.Height) / 2;
        var rest = Opening ? Step(0.93, 1, open) : Step(0.75, 0.95, open);
        if (rest > 0)
        {
            if (Word is { Length: > 0 } first && Text?.StartsWith(first, StringComparison.Ordinal) == true)
            {
                full.SetForegroundBrush(Brushes.Transparent, 0, first.Length);
            }
            using (context.PushClip(shape))
            using (context.PushOpacity(rest))
            {
                context.DrawText(full, new Point(Left + TextInset, lineTop));
            }
        }

        // One word all the way (owner 2026-12-26): its first letter travels from where it stands under the capsule,
        // reading down, to where it stands in the bar, level, and back.
        var word = Format(Word, FontWeight.SemiBold, fill);
        var turn = Step(0, 0.85, open);
        var (start, angle) = WordPlace(bar.Height, lineTop + (word.Height / 2), turn);
        var origin = new Point(0, -word.Height / 2);
        var move = Matrix.CreateRotation(angle) * Matrix.CreateTranslation(start.X, start.Y);
        // In its own colour outside the bar, white where it is over the bar: readable all the way.
        using (context.PushTransform(move))
        {
            context.DrawText(word, origin);
        }
        using (context.PushClip(shape))
        using (context.PushTransform(move))
        {
            context.DrawText(Format(Word, FontWeight.SemiBold, Brushes.White), origin);
        }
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
