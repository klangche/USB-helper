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
