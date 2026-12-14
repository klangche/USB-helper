using UsbHelper.Core.Detection;

namespace UsbHelper.Core.Topology;

/// <summary>
/// A laptop to simulate (#774): its name and the USB hubs inside it that the system does not show. Picked from a list;
/// the connected setup is judged as if it were plugged into that laptop, its hubs counted as tiers like a measured one.
/// </summary>
/// <param name="Name">The name shown in the list.</param>
/// <param name="BuiltInHubs">The hubs inside the laptop, in front of its own ports.</param>
/// <param name="Source">Where the number comes from, for the hover.</param>
public sealed record SimulatedLaptop(string Name, int BuiltInHubs, string Source)
{
    /// <summary>The laptops to pick from. Only numbers the database or an export backs; more are added as they are measured.</summary>
    public static IReadOnlyList<SimulatedLaptop> All { get; } =
    [
        new("ASUS ExpertBook B5402 (Windows, Intel)", 0, "Measured: Windows lists no hub inside it"),
        new("Windows laptop, Intel or AMD", 0, "Database: windows intel and amd"),
        new("MacBook, Apple silicon (M1 and later)", 1, "Database: M-series 1; an M1 Max reports tier limit 6"),
        new("Windows on ARM laptop", 1, "Database: the worst case, some have a hub and Windows does not say"),
        new("MacBook, Intel", 0, "Database: macos intel"),
    ];

    /// <summary>
    /// The tree as if every controller were this laptop's: a tier limit of the specification's 7 less the built-in hubs,
    /// as macOS reports it, so the count and the overview use them. Replaces a limit the system reported.
    /// </summary>
    public IReadOnlyList<UsbNode> Apply(IReadOnlyList<UsbNode> tree) =>
        [.. tree.Select(controller => controller with { TierLimit = UsbNode.SpecificationTiers - BuiltInHubs })];
}
