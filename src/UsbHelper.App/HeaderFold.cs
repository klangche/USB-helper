using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;

namespace UsbHelper.App;

/// <summary>
/// The header row, folded away on every page but Setup, so the page and the status panel use its room (owner 2026-12-30).
/// Folding, the row is cut from below and fades while the page rises; folded, only a gap as wide as the card's other edges is left.
/// </summary>
public sealed class HeaderFold : Decorator
{
    /// <summary>The room above the card while folded: the same as beside and below it.</summary>
    internal const double FoldedHeight = 16;

    public static readonly StyledProperty<double> OpennessProperty = AvaloniaProperty.Register<HeaderFold, double>(nameof(Openness), 1);

    static HeaderFold() => AffectsMeasure<HeaderFold>(OpennessProperty);

    /// <summary>1 shows the whole row, 0 folds it away.</summary>
    public double Openness
    {
        get => GetValue(OpennessProperty);
        set => SetValue(OpennessProperty, value);
    }

    /// <summary>Folds and unfolds softly from now on; not called when the system asks for reduced motion.</summary>
    internal void Animate() => Transitions = [new DoubleTransition { Property = OpennessProperty, Duration = TimeSpan.FromSeconds(0.2) * MotionPolicy.Slowdown, Easing = new Avalonia.Animation.Easings.CubicEaseOut() }];

    protected override Size MeasureOverride(Size availableSize)
    {
        var row = base.MeasureOverride(availableSize);
        return row.WithHeight(FoldedHeight + ((row.Height - FoldedHeight) * Openness));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        // The row keeps its own height and is cut, never squeezed. Unfolded nothing is cut, so the buttons' shadows stay whole.
        Child?.Arrange(new Rect(0, 0, finalSize.Width, Child.DesiredSize.Height));
        ClipToBounds = Openness < 1;
        if (Child != null)
        {
            Child.Opacity = Openness;
            Child.IsVisible = Openness > 0;
        }
        return finalSize;
    }
}
