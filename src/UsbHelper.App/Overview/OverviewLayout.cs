using SkiaSharp;

namespace UsbHelper.App.Overview;

/// <summary>The ways the visual overview (#694) can be drawn.</summary>
public enum OverviewLayoutKind
{
    Circles,
    LeftToRight,
    TopToBottom,
}

/// <summary>
/// Where each box of the overview goes in an area (#694). Every layout puts a tier on one row, column or ring, so a box's
/// tier can be read off its place:
/// Top to bottom and Left to right draw the tree, a parent centred over its children; given each box's width, Top to
/// bottom packs the boxes as tight as their tiers allow, none overlapping, spread to fill the row;
/// Circles puts the computer in the middle and each tier in a ring-shaped band around it, a parent's angle between its children's.
/// </summary>
public static class OverviewLayout
{
    /// <summary>The centre of every box of <paramref name="root"/> in <paramref name="area"/>.</summary>
    public static IReadOnlyDictionary<OverviewNode, SKPoint> Place(OverviewNode root, OverviewLayoutKind kind, SKRect area,
        Func<OverviewNode, float>? width = null)
    {
        const int tiers = OverviewNode.ShownTiers;
        var deepest = root.DeepestTier;
        var slots = Slots(root, out var leaves);
        var points = new Dictionary<OverviewNode, SKPoint>();
        switch (kind)
        {
            case OverviewLayoutKind.TopToBottom when width != null:
                {
                    var centres = Packed(root, width, out var total);
                    foreach (var (node, x) in centres)
                    {
                        points[node] = new(area.Left + x / total * area.Width, Band(area.Top, area.Height, Along(node.Tier, deepest), tiers));
                    }
                    break;
                }
            case OverviewLayoutKind.TopToBottom:
                foreach (var (node, slot) in slots)
                {
                    points[node] = new(area.Left + (slot + 0.5f) / leaves * area.Width, Band(area.Top, area.Height, Along(node.Tier, deepest), tiers));
                }
                break;
            case OverviewLayoutKind.LeftToRight:
                foreach (var (node, slot) in slots)
                {
                    points[node] = new(Band(area.Left, area.Width, Along(node.Tier, deepest), tiers), area.Top + (slot + 0.5f) / leaves * area.Height);
                }
                break;
            default:
                foreach (var (node, slot) in slots)
                {
                    var radius = Ring(area, Along(node.Tier, deepest), tiers);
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
    public static float Band(float start, float length, float tier, int tiers) => start + (tier - 0.5f) * length / tiers;

    /// <summary>
    /// Where a box of <paramref name="tier"/> sits along the tiers, in bands: its own tier up to 6; from tier 7 on, a row of
    /// its own inside the "Tier 7+" band, the death zone, those rows spread evenly across it (tier 7 alone sits in its
    /// middle), so a tree of any depth keeps the overview's seven bands.
    /// </summary>
    public static float Along(int tier, int deepest)
    {
        const int last = OverviewNode.ShownTiers;
        return tier < last ? tier : last - 0.5f + ((tier - last + 0.5f) / (Math.Max(deepest, last) - last + 1));
    }

    /// <summary>
    /// The radius the boxes of tier <paramref name="tier"/> sit on in the Circles layout: 0 for tier 1, the middle of
    /// its band for the others. Tier 1 is the disc round the computer, out to <see cref="RingEdge"/> of tier 1; tier
    /// k is the band between the edges of tiers k-1 and k, so a box sits inside its tier, not on a line.
    /// </summary>
    public static float Ring(SKRect area, float tier, int tiers) => tier <= 1 ? 0 : tier * RingStep(area, tiers);

    /// <summary>The outer edge of tier <paramref name="tier"/>'s band in the Circles layout.</summary>
    public static float RingEdge(SKRect area, int tier, int tiers) => (tier + 0.5f) * RingStep(area, tiers);

    private static float RingStep(SKRect area, int tiers) => Math.Min(area.Width, area.Height) / 2 / (tiers + 0.5f);

    /// <summary>
    /// Every box's centre along a row when each takes <paramref name="width"/> (its card and a gap), packed as tight as
    /// the tiers allow: each subtree goes as close to the one before as its rows let it, row by row, so boxes of a tier
    /// never overlap and a short branch does not take a column of its own; a parent sits over the middle of its first
    /// and last child. The width of the whole comes back in <paramref name="total"/>.
    /// </summary>
    public static Dictionary<OverviewNode, float> Packed(OverviewNode root, Func<OverviewNode, float> width, out float total)
    {
        var (centres, rows) = Pack(root, width);
        var left = rows.Values.Min(row => row.Left);
        total = rows.Values.Max(row => row.Right) - left;
        return centres.ToDictionary(pair => pair.Key, pair => pair.Value - left);
    }

    // A subtree packed about its root's centre at 0: every box's centre, and each tier's left and right edge.
    private static (Dictionary<OverviewNode, float> Centres, Dictionary<int, (float Left, float Right)> Rows) Pack(
        OverviewNode node, Func<OverviewNode, float> width)
    {
        var centres = new Dictionary<OverviewNode, float>();
        var rows = new Dictionary<int, (float Left, float Right)>();
        var offsets = new List<float>();
        foreach (var child in node.Children)
        {
            var (below, edges) = Pack(child, width);
            // As far left as every shared tier allows: right of what is already placed on it.
            var offset = offsets.Count == 0 ? 0 : edges.Where(edge => rows.ContainsKey(edge.Key))
                .Select(edge => rows[edge.Key].Right - edge.Value.Left).DefaultIfEmpty(offsets[^1]).Max();
            offsets.Add(offset);
            foreach (var (box, x) in below)
            {
                centres[box] = x + offset;
            }
            foreach (var (tier, (left, right)) in edges)
            {
                rows[tier] = rows.TryGetValue(tier, out var row) ? (Math.Min(row.Left, left + offset), Math.Max(row.Right, right + offset)) : (left + offset, right + offset);
            }
        }
        // The node over the middle of its children, then everything moved so the node is at 0.
        var middle = offsets.Count == 0 ? 0 : (offsets[0] + offsets[^1]) / 2;
        var own = width(node) / 2;
        rows[node.Tier] = rows.TryGetValue(node.Tier, out var same) ? (Math.Min(same.Left, middle - own), Math.Max(same.Right, middle + own)) : (middle - own, middle + own);
        centres[node] = middle;
        return (centres.ToDictionary(pair => pair.Key, pair => pair.Value - middle),
            rows.ToDictionary(pair => pair.Key, pair => (pair.Value.Left - middle, pair.Value.Right - middle)));
    }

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
