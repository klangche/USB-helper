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
    public static readonly StyledProperty<int?> WithComputerProperty = AvaloniaProperty.Register<TierBar, int?>(nameof(WithComputer));
    public static readonly StyledProperty<long?> GeneralRecommendedProperty = AvaloniaProperty.Register<TierBar, long?>(nameof(GeneralRecommended));
    public static readonly StyledProperty<long?> GeneralMaxProperty = AvaloniaProperty.Register<TierBar, long?>(nameof(GeneralMax));
    public static readonly StyledProperty<IBrush?> FillProperty = AvaloniaProperty.Register<TierBar, IBrush?>(nameof(Fill));
    public static readonly StyledProperty<bool> IsHeaderProperty = AvaloniaProperty.Register<TierBar, bool>(nameof(IsHeader));

    static TierBar()
    {
        AffectsRender<TierBar>(WithComputerProperty, TierProperty, RecommendedProperty, MaxProperty, GeneralRecommendedProperty, GeneralMaxProperty, FillProperty, IsHeaderProperty);
    }

    public int? Tier { get => GetValue(TierProperty); set => SetValue(TierProperty, value); }

    public long? Recommended { get => GetValue(RecommendedProperty); set => SetValue(RecommendedProperty, value); }

    public long? Max { get => GetValue(MaxProperty); set => SetValue(MaxProperty, value); }

    /// <summary>The tier with the computer's own hubs added: drawn as a dotted bar in another colour over the real one.</summary>
    public int? WithComputer { get => GetValue(WithComputerProperty); set => SetValue(WithComputerProperty, value); }

    /// <summary>The philosophy's limits for every device: drawn on every row so the lines run straight down the tree.</summary>
    public long? GeneralRecommended { get => GetValue(GeneralRecommendedProperty); set => SetValue(GeneralRecommendedProperty, value); }

    public long? GeneralMax { get => GetValue(GeneralMaxProperty); set => SetValue(GeneralMaxProperty, value); }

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
    private void UpdateVisible()
    {
        IsVisible = inDesign && (area == null || area.Bounds.Width >= 440);
        if (IsHeader && area != null)
        {
            area.LayoutUpdated -= AlignToRows;
            area.LayoutUpdated += AlignToRows;
        }
    }

    // The header sits exactly over the rows' bars: its right edge follows the first row's bar, so the numbers stand over the tiers.
    private void AlignToRows(object? sender, EventArgs e)
    {
        if (area == null || !IsHeader)
        {
            return;
        }
        var bar = area.GetVisualDescendants().OfType<TierBar>().FirstOrDefault(each => !each.IsHeader && each.IsVisible && each.Bounds.Width > 0);
        if (bar?.TranslatePoint(new Point(bar.Bounds.Width, 0), area) is not { } right)
        {
            return;
        }
        var margin = Math.Max(0, area.Bounds.Width - right.X);
        if (Math.Abs(Margin.Right - margin) > 0.5)
        {
            Margin = new Thickness(0, 0, margin, 2);
        }
    }

    protected override Size MeasureOverride(Size availableSize) => new(Width is > 0 ? Width : 126, IsHeader ? 18 : 26);

    // One grid for everything: the ruler is seven equal columns. A tier's number and dot stand in the middle of its
    // column, the bar track runs the full width, and a limit's line stands on the column's right edge, just after the tier.
    private double Span => Width is > 0 ? Width : Bounds.Width;

    private double Column => Span / Tiers;

    private double X(double tier) => (tier - 0.5) * Column;

    public override void Render(DrawingContext context)
    {
        var h = Bounds.Height;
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
                    context.DrawLine(new Pen(ink, 3, lineCap: PenLineCap.Round), new Point(2, mid), new Point(Span - 2, mid));
                }
                var shown = Math.Clamp(tier, 1, Tiers);
                var fill = Fill ?? Brushes.Green;
                context.DrawLine(new Pen(fill, 3, lineCap: PenLineCap.Round), new Point(2, mid), new Point(Math.Max(2, X(shown)), mid));
                context.DrawEllipse(fill, null, new Point(X(shown), mid), 4.5, 4.5);
                // With the computer's hubs: a dotted bar over the real one, in its own colour, ending in a ring.
                if (WithComputer is { } with && with > tier)
                {
                    var upTo = Math.Clamp(with, 1, Tiers);
                    var colour = new SolidColorBrush(Color.Parse("#00A6C8"));
                    var y = mid - 6;
                    context.DrawLine(new Pen(colour, 2.5, new DashStyle([1, 2], 0), PenLineCap.Round), new Point(2, y), new Point(X(upTo), y));
                    context.DrawEllipse(null, new Pen(colour, 1.75), new Point(X(upTo), y), 4, 4);
                }
            }
        }
        // The philosophy's lines run through every row, so together they are one line down the tree.
        void Limit(long? tier, ConnectionStatus colour, DashStyle? dash)
        {
            if (tier is not { } at || at < 1)
            {
                return;
            }
            // The line stands just after the tier the limit allows; a limit at tier 7 stands at the end of the ruler.
            var x = Math.Min(at, Tiers) * Column;
            x = Math.Min(x, Span - 0.75);
            context.DrawLine(new Pen(new SolidColorBrush(Color.Parse(StatusColors.Hex(colour))), 1.5, dash), new Point(x, 0), new Point(x, h));
        }
        // The lines for every device run straight down; a device kind with its own limit (audio, camera) adds its line on its row.
        Limit(GeneralRecommended, ConnectionStatus.Orange, new DashStyle([3, 2], 0));
        Limit(GeneralMax, ConnectionStatus.Purple, null);
        if (Recommended != GeneralRecommended)
        {
            Limit(Recommended, ConnectionStatus.Orange, new DashStyle([3, 2], 0));
        }
        if (Max != GeneralMax)
        {
            Limit(Max, ConnectionStatus.Purple, null);
        }
    }
}
