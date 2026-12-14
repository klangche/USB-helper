using System.Globalization;
using UsbHelper.Core.Database;
using UsbHelper.Core.Detection;
using UsbHelper.Core.Diagnostics;
using UsbHelper.Core.Topology;
using YamlDotNet.RepresentationModel;
using static UsbHelper.Core.Tests.Detection.TestTree;

namespace UsbHelper.Core.Tests.Database;

/// <summary>The repository's v5 database (#516), from database/v5/ after release/database.sh: v4 with Linux.</summary>
public class RealDatabaseV5Tests
{
    private static string Folder() => Path.Combine(Path.GetDirectoryName(RealDatabaseTests.DatabaseFolder())!, "v5");

    private static Dictionary<string, string> Files() =>
        Directory.EnumerateFiles(Folder(), "*.yaml", SearchOption.AllDirectories)
            .ToDictionary(path => Path.GetRelativePath(Folder(), path).Replace('\\', '/'), File.ReadAllText);

    // #660: the hardware base is not a philosophy. The log names it as USB-IF, with its limits and sources, and does not
    // list its guide among the philosophies.
    [Fact]
    public void TheLogShowsTheUsbIfBaseWithItsSourcesAndNotAsAPhilosophy()
    {
        var db = DatabaseFormats.Read(5, Files());
        var log = new EventLog();

        log.DatabaseLoaded(db);

        var lines = log.Entries.Select(entry => entry.Text).ToList();
        Assert.Contains(lines, line => line.StartsWith("USB-IF base (base.yaml, not a philosophy): usb.max_tiers 7", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.StartsWith("USB-IF base source: USB 2.0 specification", StringComparison.Ordinal));
        Assert.DoesNotContain(db.Guides[Guide.BaseId].VersionLine, lines);
        Assert.Contains(db.DefaultGuide.VersionLine, lines);
    }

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

    // #658: USB's own maximum (usb.max_tiers 7 in base.yaml) judges every system, whatever philosophy is picked, also
    // none: tier 8 is unstable. Ochno counts only the chain and USB-Helper's camera rule does not apply to a keyboard.
    [Theory]
    [InlineData(null, 5, ConnectionStatus.Grey)]
    [InlineData(null, 6, ConnectionStatus.Purple)]
    [InlineData("ochno", 4, ConnectionStatus.Green)]
    [InlineData("ochno", 6, ConnectionStatus.Purple)]
    public void UsbsMaximumTiersJudgeEveryPhilosophy(string? philosophy, int hubs, ConnectionStatus status)
    {
        var db = DatabaseFormats.Read(5, Files());
        var report = DiagnosticEvaluator.Evaluate([Controller("C1", Hub("ROOT", Behind(hubs, Device("DEVICE"))))], db.Platforms["windows-intel"], [],
            externalDisplays: 0, guide: philosophy == null ? null : db.Guides[philosophy], measured: false);

        Assert.Equal(status, report.Connections["DEVICE"]);
        Assert.Equal(hubs > 5, report.Findings.Any(finding => finding.SubjectId == "DEVICE"
            && finding.Message.StartsWith("USB-IF: Tier 8, USB limit 7", StringComparison.Ordinal)));
    }

    // #658: an M-series Mac's own hub is a hardware fact, so it counts towards USB's maximum also under a philosophy that
    // does not count it: five hubs are tier 8 there.
    [Fact]
    public void UsbsMaximumCountsTheComputersOwnHubs()
    {
        var db = DatabaseFormats.Read(5, Files());
        var report = DiagnosticEvaluator.Evaluate([Controller("C1", Hub("ROOT", Behind(5, Device("DEVICE"))))], db.Platforms["macos-apple-silicon"], [],
            externalDisplays: 0, guide: null, measured: false);

        Assert.Equal(ConnectionStatus.Purple, report.Connections["DEVICE"]);
    }

    // #742: a headset behind three hubs on a ticked M-series Mac is on tier 6, its own hub included. It is over both
    // USB-Helper's limit for every device (5) and for audio (4); one finding is told, with the stricter limit, in plain
    // words, and it says where the tier the tree does not show comes from.
    [Fact]
    public void AnAudioDeviceOverTwoLimitsGetsOneFindingWithTheStricterLimit()
    {
        var db = DatabaseFormats.Read(5, Files());
        var headset = Device("HEADSET") with { DeviceKind = UsbDeviceKind.Audio };
        var report = DiagnosticEvaluator.Evaluate([Controller("C1", Hub("ROOT", Behind(3, headset)))], db.Platforms["macos-apple-silicon"], [],
            externalDisplays: 0, guide: db.Guides["usb-helper"], measured: false);

        var finding = Assert.Single(report.Findings, finding => finding.SubjectId == "HEADSET");
        Assert.Equal("USB-Helper: Tier 6, recommended limit 4. The computer's own hub adds 1.", finding.Message);
    }

    // #664: the expected results of the data live with the data, in v5/.checks.yaml on the database branch, so a change to
    // a number and to its expected result are one pull request. Each check is a device behind a row of hubs on one
    // system, judged by one philosophy. A dot file, so the database readers leave it out.
    private static readonly string[] CheckKeys = ["name", "system", "philosophy", "hubs", "device", "this computer", "tier limit", "expect"];

    [Fact]
    public void EveryCheckInTheDatabaseGivesItsExpectedColour()
    {
        var path = Path.Combine(Folder(), ".checks.yaml");
        if (!File.Exists(path))
        {
            return; // A database from before #664.
        }
        var db = DatabaseFormats.Read(5, Files());
        var yaml = new YamlStream();
        yaml.Load(new StringReader(File.ReadAllText(path)));
        var checks = (YamlSequenceNode)((YamlMappingNode)yaml.Documents[0].RootNode)["checks"];
        var failures = new List<string>();
        foreach (var check in checks.Cast<YamlMappingNode>())
        {
            var values = check.Children.ToDictionary(pair => ((YamlScalarNode)pair.Key).Value!, pair => ((YamlScalarNode)pair.Value).Value!);
            Assert.All(values.Keys, key => Assert.Contains(key, CheckKeys));
            var name = values["name"];
            var device = values.GetValueOrDefault("device", "other") switch
            {
                "audio" => Device("DEVICE") with { DeviceKind = UsbDeviceKind.Audio },
                "camera" => Device("DEVICE") with { DeviceKind = UsbDeviceKind.Camera },
                "other" => Device("DEVICE"),
                var other => throw new InvalidDataException($"{name}: device '{other}' is not audio, camera or other."),
            };
            var controller = Controller("C1", Hub("ROOT", Behind(int.Parse(values["hubs"], CultureInfo.InvariantCulture), device)));
            if (values.TryGetValue("tier limit", out var limit))
            {
                controller = controller with { TierLimit = int.Parse(limit, CultureInfo.InvariantCulture) };
            }
            var report = DiagnosticEvaluator.Evaluate([controller], db.Platforms[values["system"]], [], externalDisplays: 0,
                guide: db.Guides[values["philosophy"]], measured: values.GetValueOrDefault("this computer") == "true");
            var expected = Enum.Parse<ConnectionStatus>(values["expect"], ignoreCase: true);
            if (report.Connections["DEVICE"] != expected)
            {
                failures.Add($"{name}: expected {expected}, got {report.Connections["DEVICE"]}");
            }
        }
        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }
}
