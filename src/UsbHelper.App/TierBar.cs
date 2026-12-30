using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Presenters;
using Avalonia.Media;
using Avalonia.VisualTree;
using UsbHelper.App.Resources;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.Diagnostics;

namespace UsbHelper.App;

/// <summary>
/// A tree row's tier on a 1 to 7 ruler (new design): a bar up to the row's tier with a dot, and the philosophy's lines
/// for this kind of device and the philosophy's general one, under the tier they allow. With
/// <see cref="Tier"/> unset it draws only the ruler's numbers and the lines' icons, over the tree's first lines.
/// </summary>
/// <summary>One limit line on the ruler: the tier it allows, whether that is a max rather than a recommendation (said on hover), and its tag (<see cref="KindGlyphs.ForTag"/>) or null for every device.</summary>
public sealed record RulerLine(long Tier, bool IsMax, string? Tag);

public sealed class TierBar : Control
{
    public const int Tiers = 7;

    public static readonly StyledProperty<int?> TierProperty = AvaloniaProperty.Register<TierBar, int?>(nameof(Tier));
    public static readonly StyledProperty<int?> WithComputerProperty = AvaloniaProperty.Register<TierBar, int?>(nameof(WithComputer));
    public static readonly StyledProperty<IBrush?> FillProperty = AvaloniaProperty.Register<TierBar, IBrush?>(nameof(Fill));
    public static readonly StyledProperty<bool> IsHeaderProperty = AvaloniaProperty.Register<TierBar, bool>(nameof(IsHeader));

    public static readonly StyledProperty<IReadOnlyList<RulerLine>?> LinesProperty = AvaloniaProperty.Register<TierBar, IReadOnlyList<RulerLine>?>(nameof(Lines));

    static TierBar()
    {
        AffectsRender<TierBar>(WithComputerProperty, TierProperty, LinesProperty, FillProperty, IsHeaderProperty);
        AffectsMeasure<TierBar>(LinesProperty, IsHeaderProperty);
        LinesProperty.Changed.AddClassHandler<TierBar>((bar, _) => bar.NameLines());
    }

    public int? Tier { get => GetValue(TierProperty); set => SetValue(TierProperty, value); }

    /// <summary>The tier with the computer's own hubs added: drawn as a dotted bar in another colour over the real one.</summary>
    public int? WithComputer { get => GetValue(WithComputerProperty); set => SetValue(WithComputerProperty, value); }

    /// <summary>The philosophy's limit lines, drawn on every row so they run straight down the tree; the header also shows each line's icons.</summary>
    public IReadOnlyList<RulerLine>? Lines { get => GetValue(LinesProperty); set => SetValue(LinesProperty, value); }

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
            Margin = new Thickness(0, 0, margin, 0); // No gap under it: the lines run on into the rows.
        }
    }

    protected override Size MeasureOverride(Size availableSize) => new(Width is > 0 ? Width : 126, IsHeader ? HeaderHeight : 26);

    // One grid for everything: the ruler is seven equal columns. A tier's number and dot stand in the middle of its
    // column, the bar track runs the full width, and a limit's line runs through the middle of its tier's column, straight under the number: a dot on the line is within the limit, past it is over.
    private double Span => Width is > 0 ? Width : Bounds.Width;

    // The header: the numbers at the top, then each line's icons under its number; the line carries on below them.
    private const double NumberRow = 15;
    private const double IconSize = 10;
    private const double IconStep = 11;

    private double HeaderHeight => NumberRow + (IconStep * Math.Max(1, Columns().Select(column => column.Count).DefaultIfEmpty(0).Max())) + 1;

    // The icons under each tier, top to bottom: each once, a device's before the general stop sign.
    private IReadOnlyList<(long Tier, IReadOnlyList<(KindGlyph Glyph, RulerLine Line)> Icons, int Count)> Columns() =>
        [.. (Lines ?? []).SelectMany(line => KindGlyphs.Marks(line.Tag).Select(glyph => (Glyph: glyph, Line: line)))
            .GroupBy(icon => Math.Min(icon.Line.Tier, Tiers))
            .Select(column => (Tier: column.Key, Icons: (IReadOnlyList<(KindGlyph, RulerLine)>)[.. column.DistinctBy(icon => icon.Glyph).OrderBy(icon => icon.Glyph == KindGlyph.Stop)]))
            .Select(column => (column.Tier, column.Icons, column.Icons.Count))];

    // One hover spot per icon and per number with a line (owner 2026-12-25): an icon names only itself, also on a line it
    // shares (owner 2026-12-30), the number all the lines under it. The hint goes away as soon as the pointer is on something else. The rest of the header says nothing.
    private readonly List<(Border Spot, long Tier, int Row)> spots = [];

    private void PlaceSpots()
    {
        foreach (var spot in spots.Select(each => each.Spot))
        {
            ToolTip.SetIsOpen(spot, false);
            VisualChildren.Remove(spot);
            LogicalChildren.Remove(spot);
        }
        spots.Clear();
        foreach (var column in Columns())
        {
            Spot(column.Tier, -1, column.Icons.Select(icon => icon.Line).Distinct().Select(line => Describe(line)));
            for (var i = 0; i < column.Count; i++)
            {
                Spot(column.Tier, i, [Describe(column.Icons[i].Line, column.Icons[i].Glyph)]);
            }
        }
        InvalidateArrange();
    }

    private void Spot(long tier, int row, IEnumerable<string> hints)
    {
        var spot = new Border { Background = Brushes.Transparent };
        ToolTip.SetTip(spot, string.Join(Environment.NewLine, hints));
        // Beside the ruler, so the hint never lies on the next icon or the rows under it.
        ToolTip.SetPlacement(spot, PlacementMode.Left);
        VisualChildren.Add(spot);
        LogicalChildren.Add(spot);
        spots.Add((spot, tier, row));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var width = Math.Min(Column, IconSize + 4);
        foreach (var (spot, tier, row) in spots)
        {
            spot.Arrange(new Rect(X(tier) - (width / 2), row < 0 ? 0 : NumberRow + (row * IconStep), width, row < 0 ? NumberRow : IconStep));
        }
        return finalSize;
    }

    // The header says in words what its icons mean.
    private void NameLines()
    {
        if (!IsHeader)
        {
            return;
        }
        Avalonia.Automation.AutomationProperties.SetName(this, string.Join(Environment.NewLine, (Lines ?? []).Select(line => Describe(line))));
        PlaceSpots();
    }

    // The line in words, for all its devices or for the one icon hovered.
    private static string Describe(RulerLine line, KindGlyph? only = null) => line.Tag == null
        ? string.Format(System.Globalization.CultureInfo.CurrentCulture, line.IsMax ? Strings.RulerGeneralMax : Strings.RulerGeneralRecommended, line.Tier)
        : string.Format(System.Globalization.CultureInfo.CurrentCulture, line.IsMax ? Strings.RulerMaxLine : Strings.RulerRecommendedLine,
            KindGlyphs.Words(only is { } glyph ? [glyph] : KindGlyphs.ForTag(line.Tag)), line.Tier);

    // Orange is a camera's or audio's line; the general one is dark grey, on a dark card light grey.
    private IBrush Ink(RulerLine line) => new SolidColorBrush(Color.Parse(
        line.Tag != null ? StatusColors.Hex(ConnectionStatus.Orange) : ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark ? "#C4C8D0" : "#4B5160"));

    // The colour of the card the ruler stands on, found among its parents.
    private IBrush CardBrush() =>
        this.GetVisualAncestors().Select(ancestor => ancestor switch
        {
            Border border => border.Background,
            ContentPresenter presenter => presenter.Background,
            Panel panel => panel.Background,
            _ => null,
        }).FirstOrDefault(brush => brush is ISolidColorBrush { Color.A: > 200 })
        ?? Brushes.Transparent;

    private double Column => Span / Tiers;

    private double X(double tier) => (tier - 0.5) * Column;

    // A tree row's height in TreeArea: the dots are spaced to divide it, so they continue evenly from row to row.
    private const int RowHeight = 24;

    /// <summary>
    /// The dotted limit line's dots between <paramref name="top"/> and <paramref name="height"/>, in device pixels. The step
    /// divides a row at this scaling, and the dots count from the bottom, so the next row carries on with the same gap,
    /// also under the header and the computer's line, whatever their height.
    /// </summary>
    internal static (IReadOnlyList<int> Tops, int Size) Dots(double top, double height, double scale)
    {
        var row = (int)Math.Round(RowHeight * scale);
        var step = Enumerable.Range(3, row - 2).Where(each => row % each == 0).MinBy(each => Math.Abs(each - (4 * scale)));
        var size = step / 2;
        var tops = new List<int>();
        for (var y = (int)Math.Round(height * scale) - step + ((step - size) / 2); y >= top * scale; y -= step)
        {
            tops.Insert(0, y);
        }
        return (tops, size);
    }

    public override void Render(DrawingContext context)
    {
        var h = Bounds.Height;
        var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        var ink = (this.TryFindResource("SystemControlForegroundBaseHighBrush", ActualThemeVariant, out var found) ? found as IBrush : null) ?? Brushes.Gray;
        if (IsHeader)
        {
            RenderHeader(context, ink);
            return;
        }
        var mid = h / 2;
        if (Tier is { } tier)
        {
            using (context.PushOpacity(0.15))
            {
                context.DrawLine(new Pen(ink, 3, lineCap: PenLineCap.Round), new Point(1.5, mid), new Point(Span - 1.5, mid));
            }
            var shown = Math.Clamp(tier, 1, Tiers);
            var fill = tier > Tiers ? new SolidColorBrush(Color.Parse(StatusColors.Hex(ConnectionStatus.Red))) : Fill ?? Brushes.Green;
            context.DrawLine(new Pen(fill, 3, lineCap: PenLineCap.Round), new Point(2, mid), new Point(Math.Max(2, X(shown)), mid));
            context.DrawEllipse(fill, null, new Point(X(shown), mid), 4.5, 4.5);
            // With the computer's hubs: the same line goes on from the real tier, dotted in its own colour, ending in a ring.
            if (WithComputer is { } with && with > tier)
            {
                var upTo = Math.Clamp(with, 1, Tiers);
                var colour = new SolidColorBrush(Color.Parse("#00A6C8"));
                // Round dots at one fixed pitch in whole device pixels, so every dot and gap is the same at any length.
                var pitch = Math.Round(6 * scale) / scale;
                for (var dot = X(shown) + pitch; dot <= X(upTo) - 6; dot += pitch)
                {
                    context.DrawEllipse(colour, null, new Point(dot, mid), 1.4, 1.4);
                }
                context.DrawEllipse(null, new Pen(colour, 1.75), new Point(X(upTo), mid), 4.5, 4.5);
            }
        }
        // The philosophy's lines run through every row, so together they are one line down the tree.
        foreach (var line in Lines ?? [])
        {
            // The line runs through the middle of the tier the limit allows, under its number.
            var x = X(Math.Min(line.Tier, Tiers));
            var colour = Ink(line);
            using (context.PushOpacity(0.8))
            {
                var (tops, size) = Dots(0, h, scale);
                var left = Math.Round((x * scale) - (size / 2.0)) / scale;
                foreach (var y in tops)
                {
                    context.DrawRectangle(colour, null, new Rect(left, y / scale, size / scale, size / scale), size / scale / 2, size / scale / 2);
                }
            }
        }
    }

    // The header lies over the first rows' part of the ruler and draws no lines of its own: the rows' lines show through, so
    // they carry on evenly. Only above a line's icons does the card's colour hide them.
    private void RenderHeader(DrawingContext context, IBrush ink)
    {
        var card = CardBrush();
        var columns = Columns();
        foreach (var column in columns)
        {
            var x = X(column.Tier);
            context.FillRectangle(card, new Rect(x - (IconSize / 2) - 1, 0, IconSize + 2, NumberRow + (column.Count * IconStep)));
        }
        foreach (var tier in Enumerable.Range(1, Tiers))
        {
            var text = new FormattedText(tier.ToString(System.Globalization.CultureInfo.CurrentCulture), System.Globalization.CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight, Typeface.Default, 11, ink);
            using (context.PushOpacity(0.6))
            {
                context.DrawText(text, new Point(X(tier) - (text.Width / 2), 0));
            }
        }
        foreach (var column in columns)
        {
            var left = Math.Min(Math.Max(0, X(column.Tier) - (IconSize / 2)), Span - IconSize);
            for (var i = 0; i < column.Count; i++)
            {
                var (glyph, line) = column.Icons[i];
                KindGlyphs.Draw(context, glyph, Ink(line), new Point(left, NumberRow + (i * IconStep)), IconSize);
            }
        }
    }
}
