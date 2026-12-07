using UsbHelper.Core.Database;

namespace UsbHelper.Core.Tests.Database;

/// <summary>Custom as a v4 philosophy (#401): custom-&lt;YYYY-MM-DD&gt;.yaml files, the newest used.</summary>
public class CustomV4Tests
{
    private static HardwareDatabase Real() => HardwareDatabase.LoadV4(
        Directory.EnumerateFiles(RealDatabaseV4Tests.Folder(), "*.yaml", SearchOption.AllDirectories)
            .ToDictionary(path => Path.GetRelativePath(RealDatabaseV4Tests.Folder(), path).Replace('\\', '/'), File.ReadAllText));

    internal static string Custom(string date, int max) => $"""
        name: Custom  # the name in the menu
        selectable: true  # true: it can be picked in the menu
        proav: 0  # general purpose
        signed off:  # who approves this version
          by: Me  # who approves it
          date: {date}  # YYYY-MM-DD
        counts: tiers  # USB tiers
        limits:  # the numbers
          tiers:  # what 'tiers' may reach
            max: {max}  # a fault above this
        """;

    [Fact]
    public void TheNewestOfTwoDatedFilesIsUsedAndTheLogNamesBoth()
    {
        var custom = CustomGuide.LoadV4(Real(), new Dictionary<string, string>
        {
            ["custom-2026-12-01.yaml"] = Custom("2026-12-01", 6),
            ["custom-2026-12-05.yaml"] = Custom("2026-12-05", 5),
        });

        Assert.Equal(CustomGuide.Id, custom.Id);
        Assert.Equal("custom-2026-12-05.yaml", custom.File);
        Assert.Equal(5L, Assert.Single(custom.Rules).Max);
        Assert.Equal("Custom: using custom-2026-12-05.yaml (signed off 2026-12-05 by Me); 1 older version kept: custom-2026-12-01.yaml", custom.VersionLine);
    }

    // Each file is checked as the database's are (#389, #396): a wrong sign-off date is an error with its file and line.
    [Fact]
    public void AFileIsCheckedAsTheDatabasesAre()
    {
        var error = Assert.Single(Assert.Throws<DatabaseException>(() => CustomGuide.LoadV4(Real(), new Dictionary<string, string>
        {
            ["custom-2026-12-01.yaml"] = Custom("2026-12-02", 6),
        })).Errors);

        Assert.Equal("custom-2026-12-01.yaml", error.File);
        Assert.Contains("must equal the date in the file name", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("custom-2026-12-01.yaml", true)]
    [InlineData("custom.yaml", false)]
    [InlineData("custom-latest.yaml", false)]
    [InlineData("mine-2026-12-01.yaml", false)]
    public void OnlyDatedCustomFilesAreVersions(string name, bool version) => Assert.Equal(version, CustomGuide.IsVersionFile(name));

    // Review of #420: a format 3 database names the reason, not "file not found".
    [Fact]
    public void AFormat3DatabaseSaysTheDatedFileNeedsFormat4()
    {
        var error = Assert.Single(Assert.Throws<DatabaseException>(() => CustomGuide.LoadV4(HardwareDatabase.Load(RealDatabaseTests.DatabaseFolder()),
            new Dictionary<string, string> { ["custom-2026-12-01.yaml"] = Custom("2026-12-01", 6) })).Errors);

        Assert.Equal("The database in use is format 3; a dated custom file needs format 4 or newer.", error.Message);
    }

    // As in the database (#389): every version is checked, so a broken older file stops a valid newer one too, and the
    // app falls back to custom.yaml; an impossible date in the name is no date.
    [Theory]
    [InlineData("custom-2026-11-01.yaml", "2026-11-02")]
    [InlineData("custom-2026-02-30.yaml", "2026-02-30")]
    public void AnyBrokenVersionStopsTheSet(string broken, string signedOn)
    {
        var errors = Assert.Throws<DatabaseException>(() => CustomGuide.LoadV4(Real(), new Dictionary<string, string>
        {
            [broken] = Custom(signedOn, 6),
            ["custom-2026-12-05.yaml"] = Custom("2026-12-05", 5),
        })).Errors;

        Assert.Equal(broken, Assert.Single(errors).File);
    }
}
