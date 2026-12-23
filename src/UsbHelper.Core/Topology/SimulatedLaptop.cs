using UsbHelper.Core.Detection;

namespace UsbHelper.Core.Topology;

/// <summary>
/// A laptop to simulate (#774): its name and the USB hubs inside it that the system does not show. Picked from a list;
/// the connected setup is judged as if it were plugged into that laptop, its hubs counted as tiers like a measured one.
/// </summary>
/// <param name="Name">The name shown in the list.</param>
/// <param name="BuiltInHubs">The hubs inside the laptop, in front of its own ports.</param>
/// <param name="Source">Where the number comes from, for the hover.</param>
/// <param name="PlatformId">The platform profile that judges it, for example <c>macos-apple-silicon</c>.</param>
public sealed record SimulatedLaptop(string Name, int BuiltInHubs, string Source, string PlatformId)
{
    /// <summary>The laptops to pick from. Each says in its name and hover whether it is measured or a database value (#818); more are added as they are measured.</summary>
    public static IReadOnlyList<SimulatedLaptop> All { get; } =
    [
        new("ASUS ExpertBook B5402 (Windows, Intel, measured)", 0, "Measured on this laptop: Windows lists no hub inside it. Only the hub count is applied, not its ports, displays or USB4.", "windows-intel"),
        new("Windows laptop, Intel or AMD (database value)", 0, "Database value for windows intel and amd, not measured on a specific laptop. Only the hub count is applied.", "windows-intel"),
        new("MacBook Pro 16-inch, M1 Max (MacBookPro18,2, measured)", 1, "Measured on a MacBookPro18,2 (Apple M1 Max, macOS 27.2.1): every controller reports UsbHostControllerTierLimit 6, so 1 hub sits inside the computer. Only the hub count is applied, not its ports or displays.", "macos-apple-silicon"),
        new("MacBook Air 15-inch, M4 (Mac16,13, measured)", 1, "Measured on a Mac16,13 (Apple M4, app 0.16.0): both controllers (AppleT8132USBXHCI) report a tier limit of 6, so 1 hub sits inside the computer. Only the hub count is applied, not its ports or displays.", "macos-apple-silicon"),
        new("MacBook, Apple silicon (M-series, database value)", 1, "Database value for every M-series Mac: 1 hub (Ochno, Lightware), tier limit 6 measured on an M1 Max only. Not measured on an M1 Pro. Only the hub count is applied.", "macos-apple-silicon"),
        new("Windows on ARM laptop (database value)", 1, "Database value, the worst case: some have a hub and Windows does not say. Not measured.", "windows-arm"),
        new("MacBook, Intel (database value)", 0, "Database value for macos intel, an owner assumption. Not measured.", "macos-intel"),
    ];

    /// <summary>
    /// The tree as if every controller were this laptop's: a tier limit of the specification's 7 less the built-in hubs,
    /// as macOS reports it, so the count and the overview use them. Replaces a limit the system reported.
    /// </summary>
    public IReadOnlyList<UsbNode> Apply(IReadOnlyList<UsbNode> tree) =>
        [.. tree.Select(controller => controller with { TierLimit = UsbNode.SpecificationTiers - BuiltInHubs })];

    /// <summary>What it adds, for a finding: "Simulated X adds one hub, counted as one tier." Always true to <see cref="BuiltInHubs"/>.</summary>
    public string Describe() => BuiltInHubs switch
    {
        0 => $"Simulated {Name} adds no hub, so no extra tier.",
        1 => $"Simulated {Name} adds one hub, counted as one tier.",
        _ => $"Simulated {Name} adds {BuiltInHubs} hubs, counted as {BuiltInHubs} tiers.",
    };
}
