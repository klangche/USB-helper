using UsbHelper.Core.Database;
using UsbHelper.Core.Detection;
using UsbHelper.Core.Diagnostics;
using UsbHelper.Core.Topology;
using static UsbHelper.Core.Tests.Detection.TestTree;

namespace UsbHelper.Core.Tests.Database;

/// <summary>The repository's v5 database (#516), from database/v5/ after release/database.sh: v4 with Linux.</summary>
public class RealDatabaseV5Tests
{
    private static string Folder() => Path.Combine(Path.GetDirectoryName(RealDatabaseTests.DatabaseFolder())!, "v5");

    private static Dictionary<string, string> Files() =>
        Directory.EnumerateFiles(Folder(), "*.yaml", SearchOption.AllDirectories)
            .ToDictionary(path => Path.GetRelativePath(Folder(), path).Replace('\\', '/'), File.ReadAllText);

    [Fact]
    public void TheWholeV5DatabaseLoadsWithTheV5Reader()
    {
        var db = DatabaseFormats.Read(5, Files());

        Assert.Equal(5, db.Format);
        Assert.Contains(Guide.DefaultId, db.Guides.Keys);
        Assert.NotEmpty(db.StandardCounts);
    }

    [Fact]
    public void LinuxReplacesUbuntuAndDebianAndThePhonesAreGone()
    {
        var platforms = DatabaseFormats.Read(5, Files()).Platforms.Keys;

        Assert.Contains(platforms, id => id.StartsWith("linux-", StringComparison.Ordinal));
        Assert.DoesNotContain(platforms, id => id.Split('-')[0] is "ubuntu" or "debian" or "android" || id.StartsWith("apple-mobile", StringComparison.Ordinal));
    }

    [Fact]
    public void ThisAppReadsV5AsItsNewestFormat() => Assert.Equal(5, DatabaseFormats.Newest);

    [Fact]
    public void ADatedCustomFileLoadsOnAV5Database()
    {
        var custom = CustomGuide.LoadV4(DatabaseFormats.Read(5, Files()),
            new Dictionary<string, string> { ["custom-2026-12-01.yaml"] = CustomV4Tests.Custom("2026-12-01", 6) });

        Assert.Equal(4, custom.Format);
    }

    private static UsbNode Behind(int hubs, UsbNode device, int from = 1) => hubs == 0 ? device : Hub($"HUB{from}", Behind(hubs - 1, device, from + 1));

    private static DiagnosticReport Evaluate(string platform, string guide, int hubs, UsbNode device, bool measured = true)
    {
        var db = DatabaseFormats.Read(5, Files());
        return DiagnosticEvaluator.Evaluate([Controller("C1", Hub("ROOT", Behind(hubs, device)))], db.Platforms[platform], [], externalDisplays: 0,
            guide: db.Guides[guide], measured: measured);
    }

    // #656: USB-Helper recommends at most 4 tiers for audio and cameras, the computer's own hubs included: two hubs are
    // green, a third is above the recommendation, and tier 8 is above the USB maximum 7. Other devices keep 5 / 7.
    [Theory]
    [InlineData(0, ConnectionStatus.Green)]
    [InlineData(2, ConnectionStatus.Green)]
    [InlineData(3, ConnectionStatus.Orange)]
    [InlineData(5, ConnectionStatus.Orange)]
    [InlineData(6, ConnectionStatus.Purple)]
    public void UsbHelperRecommendsFourTiersForAHeadset(int hubs, ConnectionStatus status)
    {
        var headset = Device("HEADSET") with { DeviceKind = UsbDeviceKind.Audio };

        Assert.Equal(status, Evaluate("windows-intel", "usb-helper", hubs, headset).Connections["HEADSET"]);
    }

    [Theory]
    [InlineData(3, ConnectionStatus.Green)]
    [InlineData(4, ConnectionStatus.Orange)]
    public void UsbHelperKeepsFiveTiersForOtherDevices(int hubs, ConnectionStatus status) =>
        Assert.Equal(status, Evaluate("windows-intel", "usb-helper", hubs, Device("KEYBOARD")).Connections["KEYBOARD"]);

    // Owner decision 2026-12-07: PureLink states nothing about the computer's own hubs, so it uses USB-Helper's default,
    // chip values included: a ticked Apple silicon Mac counts its one hub (was "at least" in #574), so it is judged exactly.
    [Fact]
    public void PureLinkJudgesATickedSystemWithItsChipValue()
    {
        var over = Evaluate("macos-apple-silicon", "purelink", 3, Device("KEYBOARD"), measured: false);
        var within = Evaluate("macos-apple-silicon", "purelink", 1, Device("KEYBOARD"), measured: false);

        Assert.Equal(ConnectionStatus.Orange, over.Connections["KEYBOARD"]);
        Assert.Contains(over.Findings, finding => finding.Message.StartsWith("PureLink: tiers 6 exceeds the recommended 4.", StringComparison.Ordinal));
        Assert.Equal(ConnectionStatus.Green, within.Connections["KEYBOARD"]);
    }

    // #574: a Mac controller that reports its tier limit has measured its own hubs, also when none is hidden (limit 7), so
    // PureLink judges this Mac instead of leaving it grey.
    [Theory]
    [InlineData(7, 1, ConnectionStatus.Green)]
    [InlineData(7, 3, ConnectionStatus.Orange)]
    [InlineData(6, 1, ConnectionStatus.Green)]
    [InlineData(6, 2, ConnectionStatus.Orange)]
    public void PureLinkJudgesThisMacWithItsMeasuredTierLimit(int tierLimit, int hubs, ConnectionStatus status)
    {
        var db = DatabaseFormats.Read(5, Files());
        var report = DiagnosticEvaluator.Evaluate([Controller("C1", Hub("ROOT", Behind(hubs, Device("HEADSET")))) with { TierLimit = tierLimit }],
            db.Platforms["macos-apple-silicon"], [], externalDisplays: 0, guide: db.Guides["purelink"]);

        Assert.Equal(status, report.Connections["HEADSET"]);
    }
}
