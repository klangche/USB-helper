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
