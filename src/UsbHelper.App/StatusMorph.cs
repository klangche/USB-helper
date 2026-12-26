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
        var letters = Letters(fill);
        var shown = Step(0.93, 0.995, Math.Min(open, pull?.At ?? open));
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

        // One word all the way (owner 2026-12-26): it runs in a pipe that stands still at the right edge. Closed, it hangs
        // down that side; opening pulls it up, round the corner and leftwards along the bar; closing runs it back.
        var places = Along(letters.Advances, Bounds.Width, lineTop + (letters.Height / 2), bar.Height, pull?.At ?? open);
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

    // How much of the string has been pulled through (0 closed, 1 open) and how fast it runs: it follows the panel softly.
    // Null until the panel first moves, and with Reduce Motion: then the word is simply where the panel's width puts it.
    private (double At, double Speed)? pull;
    private double drawnAt;
    private TimeSpan? lastFrame;
    private bool following;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != BoundsProperty)
        {
            return;
        }
        var before = drawnAt;
        drawnAt = Openness(Bounds.Width);
        if (MotionPolicy.Reduced || TopLevel.GetTopLevel(this) is not { } top)
        {
            pull = null;
        }
        else if (!following && drawnAt != before)
        {
            pull ??= (before, 0);
            following = true;
            lastFrame = null;
            top.RequestAnimationFrame(Frame);
        }
    }

    private void Frame(TimeSpan now)
    {
        var passed = lastFrame is { } last ? (now - last).TotalSeconds / MotionPolicy.Slowdown : 1.0 / 60;
        lastFrame = now;
        following = Advance(passed) && TopLevel.GetTopLevel(this) != null;
        InvalidateVisual();
        Moved?.Invoke();
        if (following)
        {
            TopLevel.GetTopLevel(this)!.RequestAnimationFrame(Frame);
        }
    }

    /// <summary>Moves the string on by <paramref name="seconds"/>; false once it rests.</summary>
    private bool Advance(double seconds)
    {
        var target = Openness(Bounds.Width);
        var next = Spring(pull ?? (target, 0), target, seconds);
        pull = next;
        return next != (target, 0);
    }

    /// <summary>
    /// The string is pulled towards <paramref name="target"/> softly: it starts gently, trails the panel and eases to a stop
    /// without swinging past.
    /// </summary>
    internal static (double At, double Speed) Spring((double At, double Speed) pull, double target, double seconds)
    {
        const double Stiffness = 16;
        // Small steps, and a stall of the machine moves it a twentieth of a second at most.
        for (var left = Math.Min(seconds, 0.05); left > 0; left -= 1.0 / 240)
        {
            var step = Math.Min(left, 1.0 / 240);
            pull.Speed += ((Stiffness * Stiffness * (target - pull.At)) - (2 * Stiffness * pull.Speed)) * step;
            pull.At += pull.Speed * step;
        }
        return Math.Abs(target - pull.At) < 0.002 && Math.Abs(pull.Speed) < 0.05 ? (target, 0) : pull;
    }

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

    // The pipe's corner and how far its standing part is from the panel's right edge (the closed rail's middle).
    private const double BendRadius = 26, PipeInset = Left + (CapsuleWidth / 2);

    /// <summary>
    /// Where each letter stands and how it is turned, on one path: level in the bar, round the corner and straight down.
    /// The corner and the standing part keep their distance to the panel's right edge, which never moves on screen, so the
    /// pipe stands still while the word runs through it. <paramref name="pulled"/> goes from 0 (hanging under the capsule)
    /// to 1 (its first letter at the start of the bar); the panel's left edge is never passed.
    /// </summary>
    internal static (Point At, double Angle)[] Along(IReadOnlyList<double> advances, double width, double lineMiddle, double barHeight, double pulled)
    {
        var corner = BendRadius * Math.PI / 2;
        var bend = width - PipeInset - BendRadius;
        // How far before the corner the first letter is: negative while it still stands in the pipe.
        var hanging = -(corner + barHeight + 10 - lineMiddle - BendRadius);
        var shown = OpenWidth - PipeInset - BendRadius - (Left + TextInset);
        var reached = Math.Min(hanging + ((shown - hanging) * Step(0, 1, pulled)), Math.Max(hanging, bend - (Left + TextInset)));
        Point OnPath(double past)
        {
            if (past <= 0)
            {
                return new Point(bend + past, lineMiddle);
            }
            if (past < corner)
            {
                var turn = past / BendRadius;
                return new Point(bend + (BendRadius * Math.Sin(turn)), lineMiddle + (BendRadius * (1 - Math.Cos(turn))));
            }
            return new Point(bend + BendRadius, lineMiddle + BendRadius + past - corner);
        }

        var places = new (Point At, double Angle)[advances.Count];
        var done = -reached;
        for (var i = 0; i < places.Length; i++)
        {
            var from = OnPath(done);
            done += advances[i];
            var to = OnPath(done);
            places[i] = (from, Math.Atan2(to.Y - from.Y, to.X - from.X));
        }
        return places;
    }

    /// <summary>
    /// How much of the pipe's lane at the right edge the word still takes: 0 once all of it lies in the bar. The content
    /// below keeps out of that lane.
    /// </summary>
    internal double InPipe
    {
        get
        {
            if (glyphs is not { } letters || Bounds.Width <= 0)
            {
                return 0;
            }
            var first = Along(letters.Advances, Bounds.Width, Bar.Height / 2, Bar.Height, pull?.At ?? Openness(Bounds.Width))[0].At;
            var room = Bounds.Width - PipeInset - BendRadius - first.X;
            return Math.Clamp((letters.Advances.Sum() - room) / 30, 0, 1);
        }
    }

    /// <summary>The word moved on without the panel changing size.</summary>
    internal event Action? Moved;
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
