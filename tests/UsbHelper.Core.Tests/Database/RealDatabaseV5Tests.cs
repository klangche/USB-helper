using UsbHelper.Core.Database;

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
}
