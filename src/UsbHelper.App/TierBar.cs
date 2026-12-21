using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.VisualTree;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.Diagnostics;

namespace UsbHelper.App;

/// <summary>
/// A tree row's tier on a 1 to 7 ruler (new design): a bar up to the row's tier with a dot, and the philosophy's lines
/// for this kind of device, orange for the recommended tier and purple for the max, just after that tier. With
/// <see cref="Tier"/> unset it draws only the ruler's numbers, as the header above the tree.
/// </summary>
public sealed class TierBar : Control
{
    public const int Tiers = 7;

    public static readonly StyledProperty<int?> TierProperty = AvaloniaProperty.Register<TierBar, int?>(nameof(Tier));
    public static readonly StyledProperty<long?> RecommendedProperty = AvaloniaProperty.Register<TierBar, long?>(nameof(Recommended));
    public static readonly StyledProperty<long?> MaxProperty = AvaloniaProperty.Register<TierBar, long?>(nameof(Max));
    public static readonly StyledProperty<IBrush?> FillProperty = AvaloniaProperty.Register<TierBar, IBrush?>(nameof(Fill));
    public static readonly StyledProperty<bool> IsHeaderProperty = AvaloniaProperty.Register<TierBar, bool>(nameof(IsHeader));

    static TierBar()
    {
        AffectsRender<TierBar>(TierProperty, RecommendedProperty, MaxProperty, FillProperty, IsHeaderProperty);
    }

    public int? Tier { get => GetValue(TierProperty); set => SetValue(TierProperty, value); }

    public long? Recommended { get => GetValue(RecommendedProperty); set => SetValue(RecommendedProperty, value); }

    public long? Max { get => GetValue(MaxProperty); set => SetValue(MaxProperty, value); }

    public IBrush? Fill { get => GetValue(FillProperty); set => SetValue(FillProperty, value); }

    /// <summary>Draw the ruler's numbers 1 to 7 instead of a row's bar.</summary>
    public bool IsHeader { get => GetValue(IsHeaderProperty); set => SetValue(IsHeaderProperty, value); }

    // The ruler belongs to the new design only; in the classic window the row stays as it was.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        inDesign = this.FindAncestorOfType<DesignShell>() != null;
        area = this.FindAncestorOfType<TreeArea>();
        if (area != null)
        {
            area.PropertyChanged += AreaChanged;
        }
        UpdateVisible();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        if (area != null)
        {
            area.PropertyChanged -= AreaChanged;
            area = null;
        }
    }

    private bool inDesign;
    private TreeArea? area;

    private void AreaChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == BoundsProperty)
        {
            UpdateVisible();
        }
    }

    // Only in a tree wide enough to keep the row's text readable next to the bar.
    private void UpdateVisible() => IsVisible = inDesign && (area == null || area.Bounds.Width >= 440);

    protected override Size MeasureOverride(Size availableSize) => new(Width is > 0 ? Width : 124, IsHeader ? 18 : 22);

    private const double Pad = 12;

    private double X(double tier) => Pad + (tier - 1) / (Tiers - 1) * (Bounds.Width - 2 * Pad);

    public override void Render(DrawingContext context)
    {
        var h = Bounds.Height;
        var step = (Bounds.Width - 2 * Pad) / (Tiers - 1);
        var ink = (this.TryFindResource("SystemControlForegroundBaseHighBrush", ActualThemeVariant, out var found) ? found as IBrush : null) ?? Brushes.Gray;
        if (IsHeader)
        {
            for (var tier = 1; tier <= Tiers; tier++)
            {
                var text = new FormattedText(tier.ToString(System.Globalization.CultureInfo.CurrentCulture), System.Globalization.CultureInfo.CurrentCulture,
                    FlowDirection.LeftToRight, Typeface.Default, 11, ink);
                using (context.PushOpacity(0.6))
                {
                    context.DrawText(text, new Point(X(tier) - text.Width / 2, (h - text.Height) / 2));
                }
            }
        }
        else
        {
            var mid = h / 2;
            if (Tier is { } tier)
            {
                using (context.PushOpacity(0.15))
                {
                    context.DrawLine(new Pen(ink, 3, lineCap: PenLineCap.Round), new Point(X(1), mid), new Point(X(Tiers), mid));
                }
                var shown = Math.Clamp(tier, 1, Tiers);
                var fill = Fill ?? Brushes.Green;
                context.DrawLine(new Pen(fill, 3, lineCap: PenLineCap.Round), new Point(X(1), mid), new Point(X(shown), mid));
                context.DrawEllipse(fill, null, new Point(X(shown), mid), 4.5, 4.5);
            }
        }
        // The philosophy's lines run through every row, so together they are one line down the tree.
        void Limit(long? tier, ConnectionStatus colour, DashStyle? dash)
        {
            if (tier is not { } at || at < 1 || at >= Tiers)
            {
                return;
            }
            var x = X(at) + step / 2;
            context.DrawLine(new Pen(new SolidColorBrush(Color.Parse(StatusColors.Hex(colour))), 1.5, dash), new Point(x, 0), new Point(x, h));
        }
        Limit(Recommended, ConnectionStatus.Orange, new DashStyle([3, 2], 0));
        Limit(Max, ConnectionStatus.Purple, null);
    }
}
