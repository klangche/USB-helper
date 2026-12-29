using System.Net;
using System.Text;
using UsbHelper.App.Update;

namespace UsbHelper.App.Tests.Update;

/// <summary>The update check against a fake GitHub Releases feed (#111).</summary>
public class UpdateCheckTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60); // Room for a busy CI runner; the timeout itself is tested with its own 0.2 s.

    // One release as the GitHub API lists it, with the zip (and the .msi, if asked) and their checksums unless left out.
    private static string Release(string tag, bool prerelease, bool checksum = true, bool draft = false, bool msi = false)
    {
        var version = tag.TrimStart('v');
        var assets = new List<string>();
        foreach (var file in msi ? new[] { "zip", "msi" } : ["zip"])
        {
            var name = $"usb-helper-{version}-windows-x64.{file}";
            assets.Add($$"""{"name":"{{name}}","browser_download_url":"https://github.com/klangche/USB-helper/releases/download/{{tag}}/{{name}}"}""");
            if (checksum)
            {
                assets.Add($$"""{"name":"{{name}}.sha256","browser_download_url":"https://github.com/klangche/USB-helper/releases/download/{{tag}}/{{name}}.sha256"}""");
            }
        }
        return $$"""{"tag_name":"{{tag}}","draft":{{(draft ? "true" : "false")}},"prerelease":{{(prerelease ? "true" : "false")}},"assets":[{{string.Join(',', assets)}}]}""";
    }

    // The release list as GitHub gives it, newest first, and its "latest" release: the newest published stable one.
    private static FakeHttp Feed(params string[] releases) =>
        Feed(releases, releases.FirstOrDefault(r => r.Contains("\"draft\":false,\"prerelease\":false", StringComparison.Ordinal)));

    private static FakeHttp Feed(string[] releases, string? latest) => new((request, _) =>
    {
        Assert.Contains("USB-helper", request.Headers.UserAgent.ToString()); // GitHub refuses requests without one
        var body = request.RequestUri!.ToString() switch
        {
            UpdateCheck.ReleasesUrl => $"[{string.Join(',', releases)}]",
            UpdateCheck.LatestUrl => latest,
            UpdateCheck.VersionsUrl => null, // no version file yet: the API is asked
            var other => throw new InvalidOperationException(other),
        };
        return Task.FromResult(body == null
            ? new HttpResponseMessage(HttpStatusCode.NotFound) // GitHub's answer when there is no stable release
            : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
    });

    private static readonly string[] Releases =
    [
        Release("v0.7.0-beta.2", prerelease: true),
        Release("v0.7.0-beta.1", prerelease: true),
        Release("v0.6.0", prerelease: false),
        Release("v0.6.0-beta.3", prerelease: true),
        Release("v0.5.0", prerelease: false),
    ];

    [Fact]
    public async Task ANewerStableOnly()
    {
        var feed = Feed(Release("v0.6.0", prerelease: false), Release("v0.6.0-beta.3", prerelease: true));

        var result = await UpdateCheck.FindAsync(feed.Client(), "0.6.0-beta.3", Timeout);

        Assert.Equal("0.6.0", result.Stable!.Version);
        Assert.Equal("https://github.com/klangche/USB-helper/releases/download/v0.6.0/usb-helper-0.6.0-windows-x64.zip", result.Stable.Download.ToString());
        Assert.Equal(result.Stable.Download + ".sha256", result.Stable.Checksum!.ToString());
        Assert.Equal("https://github.com/klangche/USB-helper/releases/tag/v0.6.0", result.Stable.Page.ToString());
        Assert.Empty(result.Betas);
        Assert.Equal("Update check: stable 0.6.0 is newer than 0.6.0-beta.3", result.Log);
    }

    [Theory]
    [InlineData("\"sha256:ab12\"", "ab12")]
    [InlineData("null", null)]
    public async Task TheAppImageIsCheckedAgainstTheSha256GitHubLists(string digest, string? sha256)
    {
        var name = UpdateKind.Linux.AssetName("0.6.0");
        var release = $$"""
            {"tag_name":"v0.6.0","draft":false,"prerelease":false,"assets":[
              {"name":"{{name}}","digest":{{digest}},"browser_download_url":"https://example.invalid/{{name}}"}]}
            """;

        var result = await UpdateCheck.FindAsync(Feed(release).Client(), "0.5.0", Timeout, UpdateKind.Linux);

        Assert.Equal(sha256, result.Stable?.Sha256);
        Assert.Null(result.Stable?.Checksum);
    }

    [Fact]
    public async Task ANewerBetaOnly()
    {
        var result = await UpdateCheck.FindAsync(Feed(Releases).Client(), "0.6.0", Timeout);

        Assert.Null(result.Stable);
        Assert.Equal("0.7.0-beta.2", result.Betas[0].Version);
        Assert.Equal("Update check: beta 0.7.0-beta.2 is newer than 0.6.0", result.Log);
    }

    [Fact]
    public async Task BothNewer()
    {
        var result = await UpdateCheck.FindAsync(Feed(Releases).Client(), "0.5.0", Timeout);

        Assert.Equal("0.6.0", result.Stable!.Version);
        Assert.Equal("0.7.0-beta.2", result.Betas[0].Version);
        Assert.Equal("Update check: stable 0.6.0 and beta 0.7.0-beta.2 are newer than 0.5.0", result.Log);
    }

    [Fact]
    public async Task NoneNewer()
    {
        var result = await UpdateCheck.FindAsync(Feed(Releases).Client(), "0.7.0-beta.2", Timeout);

        Assert.Null(result.Stable);
        Assert.Empty(result.Betas);
        Assert.Equal("Update check: 0.7.0-beta.2 is up to date (newest with a SHA-256: stable 0.6.0, beta 0.7.0-beta.2)", result.Log);
    }

    [Fact]
    public async Task AStableOlderThanAFullPageOfBetasIsFound()
    {
        // The list holds only the newest 30 releases; after many betas the stable one is no longer in it.
        var betas = Enumerable.Range(1, 30).Reverse().Select(n => Release($"v0.5.0-beta.{n}", prerelease: true)).ToArray();

        var result = await UpdateCheck.FindAsync(Feed(betas, Release("v0.4.0", prerelease: false)).Client(), "0.3.0", Timeout);

        Assert.Equal("0.4.0", result.Stable!.Version);
        Assert.Equal("0.5.0-beta.30", result.Betas[0].Version);
    }

    // Two beta lines next to each other (#511): 0.12.x from dev, 0.11.x of the last release.
    private static readonly string[] Lines =
    [
        Release("v0.12.0-beta.2", prerelease: true),
        Release("v0.11.1-beta.3", prerelease: true),
        Release("v0.12.0-beta.1", prerelease: true),
        Release("v0.11.1-beta.2", prerelease: true),
        Release("v0.11.0", prerelease: false),
        Release("v0.11.0-beta.59", prerelease: true),
    ];

    [Fact]
    public async Task TheNewestBetaOfEachLineIsOfferedNewestLineFirst()
    {
        var result = await UpdateCheck.FindAsync(Feed(Lines).Client(), "0.11.0", Timeout);

        Assert.Null(result.Stable);
        Assert.Equal(["0.12.0-beta.2", "0.11.1-beta.3"], result.Betas.Select(beta => beta.Version));
        Assert.Equal("Update check: beta 0.12.0-beta.2, 0.11.1-beta.3 is newer than 0.11.0", result.Log);
    }

    [Theory]
    [InlineData("0.11.1-beta.2", new[] { "0.12.0-beta.2", "0.11.1-beta.3" })]
    [InlineData("0.12.0-beta.1", new[] { "0.12.0-beta.2" })] // never back to the 0.11.x line
    [InlineData("0.12.0-beta.2", new string[0])]
    public async Task ABetaLineIsNeverADowngrade(string current, string[] offered)
    {
        var result = await UpdateCheck.FindAsync(Feed(Lines).Client(), current, Timeout);

        Assert.Equal(offered, result.Betas.Select(beta => beta.Version));
    }

    [Fact]
    public async Task ABetaLineAStableReleaseReplacedIsNotOffered()
    {
        var feed = Feed(Release("v0.12.0", prerelease: false), Release("v0.11.1-beta.3", prerelease: true));

        var result = await UpdateCheck.FindAsync(feed.Client(), "0.10.0", Timeout);

        Assert.Equal("0.12.0", result.Stable!.Version);
        Assert.Empty(result.Betas);
    }

    [Fact]
    public void TheListIsLongEnoughForAnOlderLine() =>
        Assert.EndsWith("?per_page=100", UpdateCheck.ReleasesUrl);

    [Fact]
    public async Task NoStableReleaseYet()
    {
        var result = await UpdateCheck.FindAsync(Feed([Release("v0.5.0-beta.1", prerelease: true)], latest: null).Client(), "0.4.0", Timeout);

        Assert.Null(result.Stable);
        Assert.Equal("0.5.0-beta.1", result.Betas[0].Version);
    }

    [Fact]
    public async Task ReleasesWithoutAChecksumOrDraftsAreNotOffered()
    {
        // Releases made before the workflow published checksums cannot be verified.
        var feed = Feed(
            Release("v0.8.0", prerelease: false, draft: true),
            Release("v0.7.0", prerelease: false, checksum: false),
            Release("v0.6.0", prerelease: false));

        var result = await UpdateCheck.FindAsync(feed.Client(), "0.5.0", Timeout);

        Assert.Equal("0.6.0", result.Stable!.Version);
    }

    [Fact]
    public async Task TheMsiInstallIsOfferedOnlyReleasesWithAnMsi()
    {
        // Releases before #124 have only the zip.
        var feed = Feed(
            Release("v0.7.0-beta.1", prerelease: true, msi: true),
            Release("v0.6.0", prerelease: false, msi: true),
            Release("v0.5.1", prerelease: false));

        var result = await UpdateCheck.FindAsync(feed.Client(), "0.5.0", Timeout, UpdateKind.Msi);

        Assert.Equal("https://github.com/klangche/USB-helper/releases/download/v0.6.0/usb-helper-0.6.0-windows-x64.msi", result.Stable!.Download.ToString());
        Assert.Equal(result.Stable.Download + ".sha256", result.Stable.Checksum!.ToString());
        Assert.Equal("0.7.0-beta.1", result.Betas[0].Version);
        Assert.EndsWith(".msi", result.Betas[0].Download.ToString());
    }

    [Fact]
    public async Task AnMsiInstallIsNotOfferedAZipOnlyRelease()
    {
        var result = await UpdateCheck.FindAsync(Feed(Release("v0.6.0", prerelease: false)).Client(), "0.5.0", Timeout, UpdateKind.Msi);

        Assert.Null(result.Stable);
    }

    [Theory]
    [InlineData("Programs/USB-helper", UpdateKind.Msi)]
    [InlineData("Programs/USB-helper/", UpdateKind.Msi)] // AppContext.BaseDirectory ends with a separator
    [InlineData("Programs/usb-helper/", UpdateKind.Msi)] // Windows paths ignore case
    [InlineData("Programs/USB-helper-0.6.0/", UpdateKind.Portable)]
    [InlineData("USB-helper/", UpdateKind.Portable)]
    public void TheMsiInstallFolderMeansAnMsiInstall(string appFolder, UpdateKind expected)
    {
        var localAppData = Path.Combine(Path.GetTempPath(), "LocalAppData");

        var kind = UpdateKinds.For(Path.Combine(localAppData, appFolder.Replace('/', Path.DirectorySeparatorChar)), localAppData);

        Assert.Equal(expected, kind);
    }

    // #721: inside the Store's MSIX the Store updates the app, wherever the package is installed.
    [Theory]
    [InlineData("Programs/USB-helper/")]
    [InlineData("WindowsApps/klangche.USB-Helper_1.0.999.0_x64__dztyewrjczn6r/")]
    public void APackagedAppIsTheStoreApp(string appFolder)
    {
        var localAppData = Path.Combine(Path.GetTempPath(), "LocalAppData");

        var kind = UpdateKinds.For(Path.Combine(localAppData, appFolder.Replace('/', Path.DirectorySeparatorChar)), localAppData, packaged: true);

        Assert.Equal(UpdateKind.Store, kind);
    }

    // The test host is never inside an MSIX package, on any system.
    [Fact]
    public void TheTestHostIsNotPackaged() => Assert.False(UpdateKinds.IsPackaged());

    [Theory]
    [InlineData("USB-helper/app/", "USB-helper")] // AppContext.BaseDirectory of app\UsbHelper.exe (#130)
    [InlineData("USB-helper/app", "USB-helper")]
    [InlineData("bin/Debug/net10.0/", "bin/Debug/net10.0")] // run from source: no app folder
    public void TheTopFolderHoldsTheAppFolder(string baseDirectory, string expected)
    {
        var root = Path.Combine(Path.GetTempPath(), "layout");

        var top = UpdateKinds.TopFolder(Path.Combine(root, baseDirectory.Replace('/', Path.DirectorySeparatorChar)));

        Assert.Equal(Path.Combine(root, expected.Replace('/', Path.DirectorySeparatorChar)), top);
    }

    [Fact]
    public async Task OfflineIsSkipped()
    {
        var offline = new FakeHttp((_, _) => throw new HttpRequestException("No such host is known."));

        var result = await UpdateCheck.FindAsync(offline.Client(), "0.6.0", Timeout);

        Assert.Null(result.Stable);
        Assert.Empty(result.Betas);
        Assert.Equal("Update check skipped: No such host is known.", result.Log);
    }

    [Fact]
    public async Task NoAnswerInTimeIsSkipped()
    {
        // Answers only when the check gives up. Without the timeout, the fallback answer makes the log wrong (#245): no
        // tight wall-clock bound, which a busy machine missed.
        var silent = new FakeHttp(async (_, cancel) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(30), cancel);
            throw new InvalidOperationException("The update check did not time out.");
        });

        var result = await UpdateCheck.FindAsync(silent.Client(), "0.6.0", TimeSpan.FromMilliseconds(200));

        Assert.Null(result.Stable);
        Assert.Equal("Update check skipped: no answer within 0.2 s", result.Log);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "Update check skipped: GitHub answered 403 Forbidden")] // the rate limit
    [InlineData(HttpStatusCode.InternalServerError, "Update check skipped: GitHub answered 500 InternalServerError")]
    public async Task AGitHubErrorIsSkipped(HttpStatusCode status, string log)
    {
        var error = new FakeHttp((_, _) => Task.FromResult(new HttpResponseMessage(status)));

        var result = await UpdateCheck.FindAsync(error.Client(), "0.6.0", Timeout);

        Assert.Null(result.Stable);
        Assert.Empty(result.Betas);
        Assert.Equal(log, result.Log);
    }

    [Fact]
    public async Task AnUnexpectedAnswerIsSkipped()
    {
        var html = new FakeHttp((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>") }));

        var result = await UpdateCheck.FindAsync(html.Client(), "0.6.0", Timeout);

        Assert.Null(result.Stable);
        Assert.StartsWith("Update check skipped: ", result.Log);
    }

    // A release with exactly these assets, each with the URL GitHub gives it.
    private static string WithAssets(string tag, bool prerelease, params string[] names)
    {
        var assets = names.Select(name => $$"""{"name":"{{name}}","browser_download_url":"https://github.com/klangche/USB-helper/releases/download/{{tag}}/{{name}}"}""");
        return $$"""{"tag_name":"{{tag}}","draft":false,"prerelease":{{(prerelease ? "true" : "false")}},"assets":[{{string.Join(',', assets)}}]}""";
    }

    private static string Mac(string tag, bool prerelease, bool dmg = true, bool checksum = true)
    {
        var name = $"usb-helper-{tag.TrimStart('v')}-macos-universal.dmg";
        return WithAssets(tag, prerelease, [.. dmg ? new[] { name } : [], .. checksum ? new[] { name + ".sha256" } : []]);
    }

    [Fact]
    public async Task AMacOsAppIsOfferedTheDmgOfTheNewestStableAndBeta()
    {
        var feed = Feed(
            Mac("v0.7.0-beta.2", prerelease: true),
            Mac("v0.6.0", prerelease: false),
            Mac("v0.5.1", prerelease: false));

        var result = await UpdateCheck.FindAsync(feed.Client(), "0.5.0", Timeout, UpdateKind.MacOs);

        Assert.Equal("https://github.com/klangche/USB-helper/releases/download/v0.6.0/usb-helper-0.6.0-macos-universal.dmg", result.Stable!.Download.ToString());
        Assert.Equal(result.Stable.Download + ".sha256", result.Stable.Checksum!.ToString());
        Assert.Equal("https://github.com/klangche/USB-helper/releases/tag/v0.6.0", result.Stable.Page.ToString());
        Assert.Equal("0.7.0-beta.2", result.Betas[0].Version);
    }

    [Fact]
    public async Task AMacOsAppSkipsABetaWithoutItsDmgOrChecksum()
    {
        // Like beta.9, whose macOS job was cancelled: the Windows files alone are not a macOS update.
        var feed = Feed(
            Release("v0.7.0-beta.3", prerelease: true),
            Mac("v0.7.0-beta.2", prerelease: true, dmg: false),
            Mac("v0.7.0-beta.1", prerelease: true, checksum: false),
            Mac("v0.6.0", prerelease: false, checksum: false));

        var result = await UpdateCheck.FindAsync(feed.Client(), "0.5.0", Timeout, UpdateKind.MacOs);

        Assert.Null(result.Stable);
        Assert.Empty(result.Betas);
    }

    [Fact]
    public async Task AMacOsAppTakesAnEarlierBetaWhenTheNewestHasNoDmg()
    {
        var feed = Feed(Release("v0.7.0-beta.9", prerelease: true), Mac("v0.7.0-beta.8", prerelease: true));

        var result = await UpdateCheck.FindAsync(feed.Client(), "0.6.0", Timeout, UpdateKind.MacOs);

        Assert.Equal("0.7.0-beta.8", result.Betas[0].Version);
    }

    [Theory]
    [InlineData(UpdateKind.Portable)]
    [InlineData(UpdateKind.Msi)]
    public async Task WindowsUpdatesIgnoreMacOsAssets(UpdateKind kind)
    {
        var feed = Feed(Mac("v0.7.0-beta.2", prerelease: true), Mac("v0.6.0", prerelease: false));

        var result = await UpdateCheck.FindAsync(feed.Client(), "0.5.0", Timeout, kind);

        Assert.Null(result.Stable);
        Assert.Empty(result.Betas);
    }

    [Fact]
    public async Task AWindowsUpdateStillFindsItsFilesOnAReleaseThatAlsoHasTheDmg()
    {
        var both = WithAssets("v0.6.0", false,
            "usb-helper-0.6.0-macos-universal.dmg", "usb-helper-0.6.0-macos-universal.dmg.sha256",
            "usb-helper-0.6.0-windows-x64.zip", "usb-helper-0.6.0-windows-x64.zip.sha256");

        var result = await UpdateCheck.FindAsync(Feed(both).Client(), "0.5.0", Timeout);

        Assert.EndsWith("windows-x64.zip", result.Stable!.Download.ToString());
    }
}
