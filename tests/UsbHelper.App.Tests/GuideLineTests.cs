using UsbHelper.Core.Database;

namespace UsbHelper.App.Tests;

/// <summary>The menu line under a guide, generated from its rules (#327).</summary>
public class GuideLineTests
{
    private const string Base = """
        schema_version: 4
        usb: { max_tiers: 7 }
        path_elements:
          root_hub: { found_by: "root hub" }
          computer_hub: { found_by: "computer_hubs" }
          hub: { found_by: "reported hubs" }
          marked_hub: { found_by: "marks" }
          cable_length: { found_by: "marks" }
          usb4_router: { found_by: "not measured yet" }
          device: { found_by: "itself" }
        device_kinds:
          camera: { usb_class: 14 }
          audio: { usb_class: 1 }
          hid: { usb_class: 3 }
        """;

    private const string Measures = """
        measures:
          chain: { counts: [computer_hub, hub, marked_hub] }
          tiers: { counts: [root_hub, computer_hub, hub, marked_hub, cable_length, device] }
          room: { counts: [hub, marked_hub] }
        """;

    // A guide whose rules are the given lines, read in a small v4 database.
    private static (Guide Guide, HardwareDatabase Db) Read(string rules)
    {
        var db = HardwareDatabase.LoadV4(new Dictionary<string, string>
        {
            ["base.yaml"] = Base,
            ["platforms/windows.yaml"] = "name: Windows\nchips:\n  intel: { name: Intel, computer_hubs: 0 }\n  amd: { name: AMD, computer_hubs: null }\n",
            [TestGuides.File("usb-helper")] = TestGuides.Signed($"name: USB Standard\nselectable: true\nproav: 0\n{Measures}\nrules:\n{rules}\n"),
        });
        return (db.DefaultGuide, db);
    }

    private static string Line(string rules)
    {
        var (guide, db) = Read(rules);
        return GuideLine.For(guide, db.Platforms);
    }

    [Theory]
    // Ochno: one hard limit on the chain.
    [InlineData("  - { measure: chain, max: 5 }", "Hubs in front: max 5")]
    // Crestron: tiers.
    [InlineData("  - { measure: tiers, max: 7 }", "Tiers: max 7")]
    // PureLink: a recommendation and a maximum.
    [InlineData("  - { measure: tiers, recommended: 4, max: 7 }", "Tiers: recommended ≤4, max 7")]
    // Ochno's room recommendation next to its chain limit.
    [InlineData("  - { measure: chain, max: 5 }\n  - { measure: room, recommended: 4 }", "Hubs in front: max 5\nHubs in the room: recommended ≤4")]
    public void EachSampleGuideHasItsLine(string rules, string line)
    {
        Assert.Equal(line, Line(rules));
    }

    [Fact]
    public void ABusThatDiffersIsNamed()
    {
        Assert.Equal("Hubs in front: max 5\nUSB 2, hubs in front: max 3", Line("  - { measure: chain, max: 5 }\n  - { measure: chain, bus: usb2, max: 3 }"));
    }

    [Fact]
    public void CameraAndAudioWithTheSameNumbersAreOnePart()
    {
        Assert.Equal("Tiers: max 7\nCamera and audio: recommended ≤3, max 4",
            Line("  - { measure: tiers, max: 7 }\n  - { measure: tiers, devices: [camera], recommended: 3, max: 4 }\n  - { measure: tiers, devices: [audio], recommended: 3, max: 4 }"));
    }

    [Fact]
    public void CameraAndAudioWithDifferentNumbersAreTwoParts()
    {
        Assert.Equal("Camera: max 4\nAudio: max 5",
            Line("  - { measure: tiers, devices: [camera], max: 4 }\n  - { measure: tiers, devices: [audio], max: 5 }"));
    }

    [Fact]
    public void NoneSaysNoLimit()
    {
        Assert.Equal("Camera, hubs in front: no limit", Line("  - { measure: chain, devices: [camera], recommended: none, max: none }"));
    }

    [Fact]
    public void AChipOverrideNamesThePlatformAndChip()
    {
        Assert.Equal("Hubs in front: max 5\nWindows AMD, hubs in front: max 4", Line("  - { measure: chain, max: 5 }\n  - { measure: chain, on: windows/amd, max: 4 }"));
    }

    // Unisynk counts the hub chain and the room as Ochno does, cameras and audio warned one lower (#457). Until the
    // database branch has unisynk-2026-12-01.yaml, its older tiers version is still the newest, so both are accepted.
    [Fact]
    public void UnisynkHasItsLine()
    {
        var db = DatabaseFormats.Read(4, EmbeddedDatabase.Files()[4]);
        var line = GuideLine.For(db.Guides["unisynk"], db.Platforms);

        Assert.True(line == "Hubs in front: max 5\nCamera and audio, hubs in front: recommended ≤4\nHubs in the room: max 4\nCamera and audio, hubs in the room: recommended ≤3"
            || line.StartsWith("Tiers: recommended ≤4, max 6\nCamera and audio: recommended ≤3, max 4\n", StringComparison.Ordinal), line);
    }

    // The generated line of each real v4 guide (#329).
    [Theory]
    [InlineData("ochno", "Hubs in front: max 5\nHubs in the room: max 4")]
    [InlineData("extron", "Hubs in front: max 5")]
    [InlineData("crestron", "Tiers: max 7")]
    [InlineData("purelink", "Tiers: recommended ≤4, max 7")]
    [InlineData("desktop", "Tiers: max 7")]
    public void EachRealGuideHasItsLine(string guide, string line)
    {
        var db = DatabaseFormats.Read(4, EmbeddedDatabase.Files()[4]);

        Assert.Equal(line, GuideLine.For(db.Guides[guide], db.Platforms));
    }

    // USB-Helper 2026-12-07 dropped the iPhone and Android limits (#516). Until that file is on the database branch (#554),
    // the older line with its per-system parts is still the newest, so both are accepted.
    [Fact]
    public void UsbHelperHasItsLine()
    {
        var db = DatabaseFormats.Read(4, EmbeddedDatabase.Files()[4]);
        var line = GuideLine.For(db.Guides["usb-helper"], db.Platforms);
        const string Common = "Tiers: recommended ≤5, max 7\nCamera and audio: recommended ≤3, max 5";

        Assert.True(line == Common || (!db.Platforms.ContainsKey("linux-intel") && line.StartsWith(Common + "\n", StringComparison.Ordinal)), line);
    }

    [Fact]
    public void AGuideThatNeedsANewerAppSaysSo()
    {
        var db = HardwareDatabase.LoadV4(new Dictionary<string, string>
        {
            ["base.yaml"] = Base,
            ["platforms/windows.yaml"] = "name: Windows\nchips:\n  intel: { name: Intel, computer_hubs: 0 }\n",
            [TestGuides.File("usb-helper")] = TestGuides.Signed($"name: USB Standard\nselectable: true\nproav: 0\n{Measures}\nrules:\n  - {{ measure: chain, max: 5 }}\n"),
            [TestGuides.File("future")] = TestGuides.Signed("name: Future\nselectable: true\nproav: 1\nrequires: [laser_link]\n"),
        });

        Assert.Equal("needs a newer USB-Helper", GuideLine.For(db.Guides["future"]));
        Assert.False(new ViewModels.GuideOption(db.Guides["future"]).IsEnabled);
    }
}
