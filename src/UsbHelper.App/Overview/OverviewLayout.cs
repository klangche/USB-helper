using SkiaSharp;

namespace UsbHelper.App.Overview;

/// <summary>The ways the visual overview (#694) can be drawn.</summary>
public enum OverviewLayoutKind
{
    Circles,
    LeftToRight,
    TopToBottom,
    Pyramid,
}

/// <summary>
/// Where each box of the overview goes in an area (#694). Every layout puts a tier on one row, column or ring, so a box's
/// tier can be read off its place:
/// Top to bottom and Left to right draw the tree, a parent centred over its children;
/// Pyramid centres each tier's row, so the rows grow downwards like a pyramid;
/// Circles puts the computer in the middle and each tier in a ring-shaped band around it, a parent's angle between its children's.
/// </summary>
public static class OverviewLayout
{
    /// <summary>The centre of every box of <paramref name="root"/> in <paramref name="area"/>.</summary>
    public static IReadOnlyDictionary<OverviewNode, SKPoint> Place(OverviewNode root, OverviewLayoutKind kind, SKRect area)
    {
        var tiers = root.LaidOutTiers;
        var slots = Slots(root, out var leaves);
        var points = new Dictionary<OverviewNode, SKPoint>();
        switch (kind)
        {
            case OverviewLayoutKind.TopToBottom:
                foreach (var (node, slot) in slots)
                {
                    points[node] = new(area.Left + (slot + 0.5f) / leaves * area.Width, Band(area.Top, area.Height, node.Tier, tiers));
                }
                break;
            case OverviewLayoutKind.LeftToRight:
                foreach (var (node, slot) in slots)
                {
                    points[node] = new(Band(area.Left, area.Width, node.Tier, tiers), area.Top + (slot + 0.5f) / leaves * area.Height);
                }
                break;
            case OverviewLayoutKind.Pyramid:
                // Each tier's boxes in the tree's order, centred, as far apart as the widest tier allows.
                var rows = root.All().GroupBy(node => node.Tier).ToDictionary(row => row.Key, row => row.OrderBy(node => slots[node]).ToList());
                var spacing = area.Width / rows.Values.Max(row => row.Count);
                foreach (var (tier, row) in rows)
                {
                    for (var i = 0; i < row.Count; i++)
                    {
                        points[row[i]] = new(area.MidX + (i - (row.Count - 1) / 2f) * spacing, Band(area.Top, area.Height, tier, tiers));
                    }
                }
                break;
            default:
                foreach (var (node, slot) in slots)
                {
                    var radius = Ring(area, node.Tier, tiers);
                    var angle = Angle(slot, leaves);
                    points[node] = new(area.MidX + radius * MathF.Cos(angle), area.MidY + radius * MathF.Sin(angle));
                }
                break;
        }
        return points;
    }

    /// <summary>
    /// The angle of a place in the Circles layout, in radians from the right, clockwise: the places share the circle,
    /// half a step off the top so no box covers the tier names there.
    /// </summary>
    public static float Angle(float slot, int leaves) => 2 * MathF.PI * (slot + 0.5f) / leaves - MathF.PI / 2;

    /// <summary>The middle of tier <paramref name="tier"/>'s band, of <paramref name="tiers"/> bands from <paramref name="start"/>.</summary>
    public static float Band(float start, float length, int tier, int tiers) => start + (tier - 0.5f) * length / tiers;

    /// <summary>
    /// The radius the boxes of tier <paramref name="tier"/> sit on in the Circles layout: 0 for tier 1, the middle of
    /// its band for the others. Tier 1 is the disc round the computer, out to <see cref="RingEdge"/> of tier 1; tier
    /// k is the band between the edges of tiers k-1 and k, so a box sits inside its tier, not on a line.
    /// </summary>
    public static float Ring(SKRect area, int tier, int tiers) => tier <= 1 ? 0 : tier * RingStep(area, tiers);

    /// <summary>The outer edge of tier <paramref name="tier"/>'s band in the Circles layout.</summary>
    public static float RingEdge(SKRect area, int tier, int tiers) => (tier + 0.5f) * RingStep(area, tiers);

    private static float RingStep(SKRect area, int tiers) => Math.Min(area.Width, area.Height) / 2 / (tiers + 0.5f);

    // A place along the cross axis for every box: leaves one apart in the tree's order, a parent in the middle of its
    // children. The number of leaves comes back in <paramref name="leaves"/>.
    private static Dictionary<OverviewNode, float> Slots(OverviewNode root, out int leaves)
    {
        var slots = new Dictionary<OverviewNode, float>();
        var next = 0;
        float Visit(OverviewNode node)
        {
            var slot = node.Children.Count == 0 ? next++ : node.Children.Select(Visit).ToList() is var below ? (below[0] + below[^1]) / 2 : 0;
            slots[node] = slot;
            return slot;
        }
        Visit(root);
        leaves = next;
        return slots;
    }
}
