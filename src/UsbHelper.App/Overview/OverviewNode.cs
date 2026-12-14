using UsbHelper.App.ViewModels;
using UsbHelper.Core.Detection;
using UsbHelper.Core.Diagnostics;

namespace UsbHelper.App.Overview;

/// <summary>What a box in the visual overview (#694) stands for.</summary>
public enum OverviewNodeKind
{
    /// <summary>The computer, with its root hub: always tier 1.</summary>
    Computer,

    /// <summary>A hub inside the computer that the system measures or reports, not one the user plugged in.</summary>
    BuiltInHub,

    Hub,
    Device,
}

/// <summary>
/// One box of the visual overview (#694): the USB tree by tier, the computer's own hubs included as their own tiers, so
/// every tier number is the one the count uses. Controllers, root hubs, ports, groups and displays are left out; what is
/// on them hangs from the nearest box above. A class, not a record: two devices with the same name are two boxes.
/// </summary>
public sealed class OverviewNode(string name, int tier, OverviewNodeKind kind, StatusLabel? status, IReadOnlyList<OverviewNode> children)
{
    public string Name { get; } = name;

    /// <summary>The USB tier: 1 for the computer's root hub, one more per hub, the computer's own hubs and marks counted.</summary>
    public int Tier { get; } = tier;

    public OverviewNodeKind Kind { get; } = kind;

    /// <summary>The line's status as the tree shows it; null for the computer and its own hubs.</summary>
    public StatusLabel? Status { get; } = status;

    public IReadOnlyList<OverviewNode> Children { get; } = children;

    /// <summary>This box and every box below it, parents first.</summary>
    public IEnumerable<OverviewNode> All() => Children.SelectMany(child => child.All()).Prepend(this);

    /// <summary>The deepest tier in the overview.</summary>
    public int DeepestTier => All().Max(node => node.Tier);

    /// <summary>
    /// The tiers the overview always shows, the most USB allows, so it is drawn at one scale whatever the tree's depth.
    /// The last band is "Tier 7+", the death zone: every box past tier 7 is grouped into it.
    /// </summary>
    public const int ShownTiers = 7;

    /// <summary>
    /// The selected philosophy's maximum tier, set on the computer's box: that tier is drawn orange and every tier past it
    /// red. Null when no philosophy is selected or it states no tier maximum.
    /// </summary>
    public long? MaxTier { get; init; }

    /// <summary>A camera, audio or camera-and-audio device (#755): drawn with its icon. Null for every other box.</summary>
    public UsbDeviceKind? Media { get; init; }

    /// <summary>
    /// The warnings of this box (#755): the selected philosophy's limits it has reached or passed, and a display
    /// duplicated for lack of MST. A box with one is drawn with an orange mark.
    /// </summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>The warnings are only "at limit" (reached, not passed): drawn in amber, not orange.</summary>
    public bool AtLimitOnly { get; init; }

    /// <summary>
    /// The overview of the tree under <paramref name="host"/>: the computer on tier 1, then its own hubs, then each
    /// counted hub and device on its tier.
    /// </summary>
    /// <param name="computerHubs">
    /// The computer's own hubs in front of a hub or device, by its id (the hidden hubs a Mac's tier limit measures, and the
    /// built-in hubs Windows reports): its tier counts them, and it hangs from the last of them.
    /// </param>
    /// <param name="maxTier">The selected philosophy's maximum tier, for <see cref="MaxTier"/>.</param>
    public static OverviewNode Build(NodeViewModel host, string computerName, Func<string, int> computerHubs, long? maxTier = null)
    {
        // The boxes on the computer itself (index 0), and on each of its own hubs (index k for the k-th hub).
        var onComputer = new List<List<OverviewNode>> { new() };
        void Collect(NodeViewModel item, List<OverviewNode>? parent, int inside)
        {
            foreach (var (child, _) in item.WrittenChildren)
            {
                if (child.Tier is not { } tier)
                {
                    Collect(child, parent, inside);
                    continue;
                }
                var target = parent;
                if (target == null)
                {
                    inside = computerHubs(child.Id);
                    while (onComputer.Count <= inside)
                    {
                        onComputer.Add([]);
                    }
                    target = onComputer[inside];
                }
                var below = new List<OverviewNode>();
                target.Add(new OverviewNode(child.Text, tier + inside, child.IsDevice ? OverviewNodeKind.Device : OverviewNodeKind.Hub, child.Label, below)
                {
                    Media = child.DeviceKind is UsbDeviceKind.Camera or UsbDeviceKind.Audio or UsbDeviceKind.CameraAndAudio ? child.DeviceKind : null,
                    AtLimitOnly = child.IsAtLimitOnly && child.WarningBadge == null,
                    Warnings = [.. child.LimitBadges.Where(badge => badge.IsWarning).Select(badge => badge.Text),
                        .. child.WarningBadge == null ? [] : (string[])[Resources.Strings.NoMstTip]],
                });
                Collect(child, below, inside);
            }
        }
        Collect(host, null, 0);

        // The computer's own hubs as a chain, the deepest first, each holding what is on it and the next one.
        OverviewNode? next = null;
        for (var k = onComputer.Count - 1; k >= 1; k--)
        {
            next = new OverviewNode(Resources.Strings.OverviewBuiltInHub, k + 1, OverviewNodeKind.BuiltInHub, null,
                next == null ? onComputer[k] : [next, .. onComputer[k]]);
        }
        return new OverviewNode(computerName, 1, OverviewNodeKind.Computer, null, next == null ? onComputer[0] : [next, .. onComputer[0]])
        {
            MaxTier = maxTier,
        };
    }
}
