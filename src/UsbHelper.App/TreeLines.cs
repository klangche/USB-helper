using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using UsbHelper.App.ViewModels;

namespace UsbHelper.App;

/// <summary>
/// The tree lines left of one tree item (tree style B, owner decision in #43): a column per ancestor whose trunk
/// continues past this row, then the rounded elbow to this item, then a node column with a dot and, when the item
/// shows its children, the start of its own trunk. Every trunk segment is in the worst status of what it leads to (#89);
/// the elbow to a hub or device is in its own status colour, dashed when the user marked it as an active cable or
/// extender (#76). The child, the "+" that adds an active cable (#90), sits in the middle of the elbow's horizontal line.
/// </summary>
public sealed class TreeLines : Decorator
{
    /// <summary>Wide enough for the "+" on the elbow's horizontal line between the curve and the dot.</summary>
    public const double ColumnWidth = 24;
    private const double Radius = 6;
    private const double DotRadius = 2.5;

    private static readonly Dictionary<string, IPen> TrunkPens = [];

    /// <summary>One colour per ancestor column, null where that ancestor's trunk does not continue past this row.</summary>
    public static readonly StyledProperty<IReadOnlyList<string?>?> GuidesProperty =
        AvaloniaProperty.Register<TreeLines, IReadOnlyList<string?>?>(nameof(Guides));

    public static readonly StyledProperty<bool> HasLineProperty = AvaloniaProperty.Register<TreeLines, bool>(nameof(HasLine));

    public static readonly StyledProperty<bool> IsLastProperty = AvaloniaProperty.Register<TreeLines, bool>(nameof(IsLast));

    public static readonly StyledProperty<bool> HasChildrenProperty = AvaloniaProperty.Register<TreeLines, bool>(nameof(HasChildren));

    /// <summary>Status lines are drawn a little thicker than the trunks.</summary>
    public static readonly StyledProperty<bool> HasStatusProperty = AvaloniaProperty.Register<TreeLines, bool>(nameof(HasStatus));

    /// <summary>The user marked the elbow as an active cable or extender: it is drawn dashed.</summary>
    public static readonly StyledProperty<bool> IsDashedProperty = AvaloniaProperty.Register<TreeLines, bool>(nameof(IsDashed));

    public static readonly StyledProperty<IBrush?> ElbowBrushProperty = AvaloniaProperty.Register<TreeLines, IBrush?>(nameof(ElbowBrush));

    /// <summary>The parent's trunk down to the elbow.</summary>
    public static readonly StyledProperty<string?> TrunkAboveProperty = AvaloniaProperty.Register<TreeLines, string?>(nameof(TrunkAbove));

    /// <summary>The parent's trunk on past the elbow, unless this is the last child.</summary>
    public static readonly StyledProperty<string?> TrunkBelowProperty = AvaloniaProperty.Register<TreeLines, string?>(nameof(TrunkBelow));

    /// <summary>The item's own trunk, from its dot down.</summary>
    public static readonly StyledProperty<string?> TrunkProperty = AvaloniaProperty.Register<TreeLines, string?>(nameof(Trunk));

    /// <summary>
    /// The host's second trunk (#828): when the host has displays, its row has two dots side by side, the first with the
    /// trunk of the Displays line, in this colour, the second with the USB trunk. Null for every other item.
    /// </summary>
    /// <summary>The first guide column is the host's Displays trunk: it is drawn closer to the USB trunk.</summary>
    public static readonly StyledProperty<bool> DisplayGuideProperty = AvaloniaProperty.Register<TreeLines, bool>(nameof(DisplayGuide));

    public bool DisplayGuide
    {
        get => GetValue(DisplayGuideProperty);
        set => SetValue(DisplayGuideProperty, value);
    }

    /// <summary>How far the Displays trunk is moved toward the USB trunk, so the two lines sit close.</summary>
    private const double DisplayShift = 10;

    /// <summary>The item has nothing on its own line: no dot and no trunk.</summary>
    public static readonly StyledProperty<bool> NoNodeProperty = AvaloniaProperty.Register<TreeLines, bool>(nameof(NoNode));

    public bool NoNode
    {
        get => GetValue(NoNodeProperty);
        set => SetValue(NoNodeProperty, value);
    }

    public static readonly StyledProperty<string?> SecondTrunkProperty = AvaloniaProperty.Register<TreeLines, string?>(nameof(SecondTrunk));

    static TreeLines()
    {
        AffectsMeasure<TreeLines>(GuidesProperty, HasLineProperty, SecondTrunkProperty);
        AffectsRender<TreeLines>(DisplayGuideProperty, NoNodeProperty);
        AffectsRender<TreeLines>(GuidesProperty, HasLineProperty, IsLastProperty, HasChildrenProperty, HasStatusProperty, IsDashedProperty, ElbowBrushProperty,
            TrunkAboveProperty, TrunkBelowProperty, TrunkProperty, SecondTrunkProperty);
    }

    public string? SecondTrunk
    {
        get => GetValue(SecondTrunkProperty);
        set => SetValue(SecondTrunkProperty, value);
    }

    public IReadOnlyList<string?>? Guides
    {
        get => GetValue(GuidesProperty);
        set => SetValue(GuidesProperty, value);
    }

    public bool HasLine
    {
        get => GetValue(HasLineProperty);
        set => SetValue(HasLineProperty, value);
    }

    public bool IsLast
    {
        get => GetValue(IsLastProperty);
        set => SetValue(IsLastProperty, value);
    }

    public bool HasChildren
    {
        get => GetValue(HasChildrenProperty);
        set => SetValue(HasChildrenProperty, value);
    }

    public bool HasStatus
    {
        get => GetValue(HasStatusProperty);
        set => SetValue(HasStatusProperty, value);
    }

    public bool IsDashed
    {
        get => GetValue(IsDashedProperty);
        set => SetValue(IsDashedProperty, value);
    }

    public IBrush? ElbowBrush
    {
        get => GetValue(ElbowBrushProperty);
        set => SetValue(ElbowBrushProperty, value);
    }

    public string? TrunkAbove
    {
        get => GetValue(TrunkAboveProperty);
        set => SetValue(TrunkAboveProperty, value);
    }

    public string? TrunkBelow
    {
        get => GetValue(TrunkBelowProperty);
        set => SetValue(TrunkBelowProperty, value);
    }

    public string? Trunk
    {
        get => GetValue(TrunkProperty);
        set => SetValue(TrunkProperty, value);
    }

    // Guides, elbow (only with a line), node.
    private int Columns => (HasLine ? (Guides?.Count ?? 0) + 1 : 0) + 1 + (SecondTrunk == null ? 0 : 1);

    protected override Size MeasureOverride(Size availableSize)
    {
        Child?.Measure(availableSize);
        return new(Columns * ColumnWidth, 0);
    }

    // The child is centred on the elbow's horizontal line, between the end of the curve and the dot, so the line
    // shows on both sides of it.
    protected override Size ArrangeOverride(Size finalSize)
    {
        if (Child is { } child)
        {
            var elbow = Center(Guides?.Count ?? 0);
            var x = (elbow + Radius + Center((Guides?.Count ?? 0) + 1) - DotRadius) / 2;
            var size = child.DesiredSize;
            child.Arrange(new Rect(x - (size.Width / 2), Math.Round(finalSize.Height / 2) + 0.5 - (size.Height / 2), size.Width, size.Height));
        }
        return finalSize;
    }

    public override void Render(DrawingContext context)
    {
        var height = Bounds.Height;
        var middle = Math.Round(height / 2) + 0.5;
        var brush = ElbowBrush ?? TrunkPen(StatusColors.Trunk).Brush;
        // A marked line is thicker and dashed, so it is clearly the user's and not detected.
        var statusPen = IsDashed ? new Pen(brush, 2, new DashStyle([1, 1], 0)) : new Pen(brush, HasStatus ? 1.5 : 1);
        var column = 0;

        if (HasLine)
        {
            foreach (var trunk in Guides ?? [])
            {
                if (trunk != null)
                {
                    var x = Center(column) + (column == 0 && DisplayGuide ? DisplayShift : 0);
                    context.DrawLine(TrunkPen(trunk), new Point(x, 0), new Point(x, height));
                }
                column++;
            }
            var elbow = Center(column) + (column == 0 && DisplayGuide ? DisplayShift : 0);
            // The parent's trunk down to the curve, and on past this row unless this is the last child.
            context.DrawLine(TrunkPen(TrunkAbove), new Point(elbow, 0), new Point(elbow, middle - Radius));
            if (!IsLast)
            {
                context.DrawLine(TrunkPen(TrunkBelow), new Point(elbow, middle - Radius), new Point(elbow, height));
            }
            var curve = new StreamGeometry();
            using (var draw = curve.Open())
            {
                draw.BeginFigure(new Point(elbow, middle - Radius), false);
                draw.ArcTo(new Point(elbow + Radius, middle), new Size(Radius, Radius), 0, false, SweepDirection.CounterClockwise);
                draw.LineTo(new Point(Center(column + 1), middle));
                draw.EndFigure(false);
            }
            context.DrawGeometry(null, statusPen, curve);
            column++;
        }

        if (SecondTrunk != null)
        {
            // The Displays line leaves the host on its own, beside the USB trunk (#828).
            var second = Center(column) + DisplayShift;
            context.DrawLine(TrunkPen(SecondTrunk), new Point(second, middle), new Point(second, height));
            context.DrawEllipse(TrunkPen(SecondTrunk).Brush, null, new Point(second, middle), DotRadius, DotRadius);
            column++;
        }

        if (NoNode)
        {
            return;
        }
        var node = Center(column);
        if (HasChildren)
        {
            context.DrawLine(TrunkPen(Trunk), new Point(node, middle), new Point(node, height));
        }
        context.DrawEllipse(brush, null, new Point(node, middle), DotRadius, DotRadius);
    }

    // One shared pen per colour; the colours are the few status colours.
    private static IPen TrunkPen(string? hex)
    {
        hex ??= StatusColors.Trunk;
        if (!TrunkPens.TryGetValue(hex, out var pen))
        {
            pen = new ImmutablePen(Color.Parse(hex).ToUInt32(), 1);
            TrunkPens[hex] = pen;
        }
        return pen;
    }

    // Half a pixel off the column centre keeps one-pixel lines sharp.
    private static double Center(int column) => (column * ColumnWidth) + (ColumnWidth / 2) + 0.5;
}
