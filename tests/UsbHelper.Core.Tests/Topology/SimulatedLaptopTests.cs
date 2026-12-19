using UsbHelper.Core.Topology;
using static UsbHelper.Core.Tests.Detection.TestTree;

namespace UsbHelper.Core.Tests.Topology;

/// <summary>Simulating a laptop (#774): its built-in hubs count as computer hubs in front of every port.</summary>
public class SimulatedLaptopTests
{
    private static readonly IReadOnlyList<Core.Detection.UsbNode> Setup = [Controller("C1", Hub("ROOT", Device("DOCK")))];

    [Fact]
    public void AnAppleSiliconMacAddsOneHub()
    {
        var mac = SimulatedLaptop.All.Single(laptop => laptop.Name.StartsWith("MacBook, Apple silicon", StringComparison.Ordinal));
        Assert.Single(TopologyCounts.Paths(mac.Apply(Setup))["DOCK"].ComputerHubs);
    }

    // Measured on a real MacBookPro18,2 (project fixture): tier limit 6 is one hub inside.
    [Fact]
    public void TheM1MaxMacbookProIsMeasuredWithOneHub()
    {
        var mac = SimulatedLaptop.All.Single(laptop => laptop.Name.Contains("M1 Max", StringComparison.Ordinal));
        Assert.Equal(1, mac.BuiltInHubs);
        Assert.Contains("measured", mac.Name, StringComparison.Ordinal);
    }

    // Measured on a real Mac16,13 (setup.json from the owner): both controllers report tier limit 6.
    [Fact]
    public void TheM4MacbookAirIsMeasuredWithOneHub()
    {
        var mac = SimulatedLaptop.All.Single(laptop => laptop.Name.Contains("Mac16,13", StringComparison.Ordinal));
        Assert.Equal(1, mac.BuiltInHubs);
    }

    // Each laptop is judged like its platform, as its own result row.
    [Fact]
    public void EveryLaptopNamesItsPlatform()
    {
        Assert.All(SimulatedLaptop.All, laptop => Assert.Contains(laptop.PlatformId, new[] { "windows-intel", "windows-arm", "macos-apple-silicon", "macos-intel" }));
        Assert.Equal("macos-apple-silicon", SimulatedLaptop.All.Single(laptop => laptop.Name.Contains("Mac16,13", StringComparison.Ordinal)).PlatformId);
    }

    [Fact]
    public void ALaptopWithoutAHubIsMeasuredAsNone()
    {
        var asus = SimulatedLaptop.All.Single(laptop => laptop.Name.StartsWith("ASUS", StringComparison.Ordinal));
        var path = TopologyCounts.Paths(asus.Apply(Setup))["DOCK"];
        Assert.Empty(path.ComputerHubs);
        Assert.True(path.ComputerHubsMeasured);
    }

    [Fact]
    public void ItReplacesALimitTheSystemReported()
    {
        var asus = SimulatedLaptop.All.Single(laptop => laptop.Name.StartsWith("ASUS", StringComparison.Ordinal));
        Assert.Empty(TopologyCounts.Paths(asus.Apply([Setup[0] with { TierLimit = 6 }]))["DOCK"].ComputerHubs);
    }
}
