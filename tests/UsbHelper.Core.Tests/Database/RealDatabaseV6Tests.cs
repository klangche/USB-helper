using System.Text.RegularExpressions;
using UsbHelper.Core.Database;

namespace UsbHelper.Core.Tests.Database;

/// <summary>The repository's v6 database, from database/v6/ after release/database.sh: v5 with a display limit per chip.</summary>
public class RealDatabaseV6Tests
{
    private static Dictionary<string, string> Files()
    {
        var folder = Path.Combine(Path.GetDirectoryName(RealDatabaseTests.DatabaseFolder())!, "v6");
        return Directory.EnumerateFiles(folder, "*.yaml", SearchOption.AllDirectories)
            .ToDictionary(path => Path.GetRelativePath(folder, path).Replace('\\', '/'), File.ReadAllText);
    }

    // Owner decision 2026-12-15: the lowest standard limit per system and chip, so a display count is judged by the
    // ticked systems and never needs a file per machine.
    [Theory]
    [InlineData("macos-apple-silicon", 1)]
    [InlineData("windows-intel", 2)]
    [InlineData("windows-amd", 2)]
    public void EverySystemWithAStandardHasItsLowestDisplayLimit(string system, long limit)
    {
        var db = DatabaseFormats.Read(6, Files());

        Assert.Equal(limit, db.Platforms[system].Find("displays.max_external")?.Scalar);
    }

    // A v5 app refuses a field it does not know, which is why the field is in a new folder.
    [Fact]
    public void AV5DatabaseRefusesAPlatformDisplayLimit()
    {
        var files = Files();
        files["base.yaml"] = files["base.yaml"].Replace("schema_version: 6", "schema_version: 5");

        Assert.Throws<DatabaseException>(() => DatabaseFormats.Read(5, files));
    }

    // Owner, 2026-12-15: from v6 on, an addition is a minor version (schema_minor in base.yaml), not a new folder.
    [Fact]
    public void AFileOfANewerMinorMayHaveFieldsThisAppDoesNotKnow()
    {
        var files = Files();
        files["base.yaml"] = Regex.Replace(files["base.yaml"], @"schema_minor: \d+", "schema_minor: 99");
        files["platforms/macos.yaml"] = files["platforms/macos.yaml"].Replace("name: macOS", "name: macOS\nfuture_field: 3");

        DatabaseFormats.Read(6, files);
    }

    [Fact]
    public void AnUnknownFieldIsStillAnErrorInTheMinorThisAppKnows()
    {
        var files = Files();
        files["platforms/macos.yaml"] = files["platforms/macos.yaml"].Replace("name: macOS", "name: macOS\nfuture_field: 3");

        Assert.Throws<DatabaseException>(() => DatabaseFormats.Read(6, files));
    }

    // The words about camera and audio formats are data (schema minor 1): levels are changed or added in base.yaml.
    [Fact]
    public void TheQualityLevelsAreReadInTheFilesOrder()
    {
        var files = Files();
        var at = files["base.yaml"].IndexOf("\nquality:", StringComparison.Ordinal);
        var rest = at < 0 ? files["base.yaml"] : files["base.yaml"][..at] + files["base.yaml"][files["base.yaml"].IndexOf("\n# The parts", StringComparison.Ordinal)..];
        files["base.yaml"] = rest + """

            quality:
              camera_note: rated over USB
              camera:
                - { width: 3840, height: 2160, fps: 30, text: big }
                - { text: below }
              audio:
                - { hz: 16000, text: good }
            """;

        var quality = DatabaseFormats.Read(6, files).Quality;

        Assert.Equal([new QualityLevel("big", 3840, 2160, 30), new QualityLevel("below")], quality.Camera);
        Assert.Equal([new QualityLevel("good", Hz: 16000)], quality.Audio);
        Assert.Equal("rated over USB", quality.CameraNote);
    }
}
