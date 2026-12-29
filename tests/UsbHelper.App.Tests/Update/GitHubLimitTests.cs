using System.Net;
using System.Text;
using UsbHelper.App.Update;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.Database;
using UsbHelper.Core.Detection;
using UsbHelper.Core.Diagnostics;

namespace UsbHelper.App.Tests.Update;

/// <summary>Few requests to GitHub, and a clear answer at its hourly limit.</summary>
public sealed class GitHubLimitTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("usb-helper-content-").FullName;
    private readonly EventLog log = new();
    private string head = new('a', 40);

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private static HttpResponseMessage Json(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8) };

    // Every commit is from 2020, so no folder has anything newer than what is in use.
    private string Commit() => "[{\"sha\":\"" + head + "\",\"commit\":{\"committer\":{\"date\":\"2020-01-01T00:00:00Z\"}}}]";

    private ContentUpdate Content(FakeHttp http, string inUse = "x")
    {
        var settings = new SettingsViewModel();
        var window = new MainViewModel(new ComputerIdentity("LENOVO", "21K5"), log: log);
        var builtIn = new DatabaseVersion(new string('f', 40), new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), BuiltIn: true);
        window.DatabaseFormat = 3;
        window.LoadDatabase(null, [], builtIn);
        var database = new DatabaseUpdate(http.Client(), "1.0.0", new DatabaseCache(Path.Combine(folder, "database"), 3), window, log,
            TimeSpan.FromSeconds(60), settings, builtIn, formats: [3]);
        var standards = new StandardsUpdate(http.Client(), "1.0.0", Path.Combine(folder, "standards"), log, TimeSpan.FromSeconds(60), settings, builtIn);
        return new ContentUpdate(http.Client(), "1.0.0", Path.Combine(folder, "checked.txt"), log, TimeSpan.FromSeconds(60), settings, database, standards, () => inUse);
    }

    [Fact]
    public async Task AnUnchangedDatabaseBranchCostsOneRequest()
    {
        var http = new FakeHttp((_, _) => Task.FromResult(Json(Commit())));
        await Content(http).CheckAsync();
        Assert.Equal(3, http.Requests.Count); // the branch, the database's folder and the standards folder

        http.Requests.Clear();
        await Content(http).CheckAsync();
        Assert.Empty(http.Requests); // within the hour an automatic check asks nothing

        AnHourPasses("checked.txt");
        await Content(http).CheckAsync();

        Assert.Equal([DatabaseCheck.HeadUrl], http.Requests.Select(uri => uri.ToString()));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ANewCommitOrALostCacheChecksTheFoldersAgain(bool newCommit)
    {
        var http = new FakeHttp((_, _) => Task.FromResult(Json(Commit())));
        await Content(http).CheckAsync();
        http.Requests.Clear();

        head = newCommit ? new string('b', 40) : head;
        await Content(http, newCommit ? "x" : "lost").CheckAsync(asked: newCommit); // a lost cache does not wait

        Assert.Equal(3, http.Requests.Count);
    }

    [Fact]
    public async Task AFailedCheckIsMadeAgain()
    {
        var http = new FakeHttp((request, _) => Task.FromResult(
            request.RequestUri!.ToString() == DatabaseCheck.HeadUrl ? Json(Commit()) : new HttpResponseMessage(HttpStatusCode.NotFound)));
        await Content(http).CheckAsync();
        http.Requests.Clear();

        await Content(http).CheckAsync();

        Assert.Equal(3, http.Requests.Count);
    }

    [Fact]
    public async Task TheHourlyLimitSaysWhenToTryAgain()
    {
        var reset = new DateTimeOffset(2026, 12, 28, 15, 40, 0, TimeSpan.Zero);
        // 50 s before it: the time named is rounded up to the minute.
        var http = new FakeHttp((_, _) =>
        {
            var refused = new HttpResponseMessage(HttpStatusCode.Forbidden);
            refused.Headers.Add("X-RateLimit-Remaining", "0");
            refused.Headers.Add("X-RateLimit-Reset", (reset.ToUnixTimeSeconds() - 50).ToString());
            refused.Content = new StringContent("""{"message":"API rate limit exceeded for 203.0.113.7 (and 2001:db8::1)."}""");
            return Task.FromResult(refused);
        });
        var expected = $"too many checks from this network. Try again after {reset.ToLocalTime():HH\\:mm}";

        var result = await UpdateCheck.FindAsync(http.Client(), "1.0.0", TimeSpan.FromSeconds(60));
        await Content(http).CheckAsync();

        var detail = $"GitHub answered 403 Forbidden, requests left: 0, limit resets {reset.ToLocalTime():HH\\:mm}, API rate limit exceeded for this address (and this address).";
        Assert.Equal(expected, result.SkippedBecause);
        Assert.Equal($"Update check skipped: {expected} ({detail})", result.Log);
        Assert.Contains(log.Entries, entry => entry.Text == $"Database and USB standards page update check skipped: {expected} ({detail})");
    }

    [Fact]
    public async Task LatestIsAskedOnlyWithoutAStableReleaseInTheList()
    {
        var stable = """{"tag_name":"v1.0.0","draft":false,"prerelease":false,"assets":[]}""";
        var listed = stable;
        // No version file, so the API is asked.
        var http = new FakeHttp((request, _) => Task.FromResult(request.RequestUri!.ToString() == UpdateCheck.VersionsUrl
            ? new HttpResponseMessage(HttpStatusCode.NotFound)
            : Json(request.RequestUri!.ToString() == UpdateCheck.LatestUrl ? stable : $"[{listed}]")));

        await UpdateCheck.FindAsync(http.Client(), "1.0.0", TimeSpan.FromSeconds(60));
        Assert.Equal([UpdateCheck.VersionsUrl, UpdateCheck.ReleasesUrl], http.Requests.Select(uri => uri.ToString()));

        listed = """{"tag_name":"v1.1.0-beta.1","draft":false,"prerelease":true,"assets":[]}""";
        http.Requests.Clear();
        await UpdateCheck.FindAsync(http.Client(), "1.0.0", TimeSpan.FromSeconds(60));
        Assert.Equal([UpdateCheck.VersionsUrl, UpdateCheck.ReleasesUrl, UpdateCheck.LatestUrl], http.Requests.Select(uri => uri.ToString()));
    }

    [Fact]
    public async Task TheVersionFileNeedsNoApiAndIsReusedForAnHour()
    {
        var release = """{"tag_name":"v1.1.0","draft":false,"prerelease":false,"assets":[{"name":"usb-helper-1.1.0-windows-x64.zip","browser_download_url":"https://github.com/klangche/USB-helper/releases/download/v1.1.0/a.zip"},{"name":"usb-helper-1.1.0-windows-x64.zip.sha256","browser_download_url":"https://github.com/klangche/USB-helper/releases/download/v1.1.0/a.zip.sha256"}]}""";
        var http = new FakeHttp((_, _) => Task.FromResult(Json($"[{release}]")));
        var saved = Path.Combine(folder, "releases-checked.json");
        Task<UpdateCheckResult> Find(bool useSaved) =>
            UpdateCheck.FindAsync(http.Client(), "1.0.0", TimeSpan.FromSeconds(60), saved: saved, useSaved: useSaved);

        Assert.Equal("1.1.0", (await Find(useSaved: true)).Stable?.Version);
        Assert.Equal("1.1.0", (await Find(useSaved: true)).Stable?.Version); // the saved answer
        Assert.Equal([UpdateCheck.VersionsUrl], http.Requests.Select(uri => uri.ToString()));

        await Find(useSaved: false); // "Check for updates"
        AnHourPasses("releases-checked.json");
        await Find(useSaved: true);
        Assert.Equal(3, http.Requests.Count);
    }

    [Fact]
    public async Task AVersionFileNamingAnotherAddressIsNotUsed()
    {
        var http = new FakeHttp((request, _) => Task.FromResult(Json(request.RequestUri!.ToString() == UpdateCheck.VersionsUrl
            ? """[{"tag_name":"v9.0.0","draft":false,"prerelease":false,"assets":[{"name":"a","browser_download_url":"https://example.invalid/a"}]}]"""
            : """[{"tag_name":"v1.0.0","draft":false,"prerelease":false,"assets":[]}]""")));

        await UpdateCheck.FindAsync(http.Client(), "1.0.0", TimeSpan.FromSeconds(60));

        Assert.Equal([UpdateCheck.VersionsUrl, UpdateCheck.ReleasesUrl], http.Requests.Select(uri => uri.ToString()));
    }

    private void AnHourPasses(string file) =>
        File.SetLastWriteTimeUtc(Path.Combine(folder, file), DateTime.UtcNow - UpdateCheck.CheckInterval - TimeSpan.FromMinutes(1));

    [Fact]
    public async Task RefreshDoesNotAskForANewAppAgainWithin15Minutes()
    {
        var http = new FakeHttp((_, _) => Task.FromResult(Json("""[{"tag_name":"v1.0.0","draft":false,"prerelease":false,"assets":[]}]""")));
        var model = new UpdateViewModel(http.Client(), "1.0.0", UpdateKind.Portable, folder, _ => { }, _ => { }, log, TimeSpan.FromSeconds(60));
        await model.CheckAsync();

        await model.CheckOnRefreshAsync();
        Assert.Single(http.Requests);
        await model.CheckAsync(fromMenu: true); // "Check for updates" always asks
        Assert.Equal(2, http.Requests.Count);
        model.Skip.Execute(null);
        model.RefreshAfter = TimeSpan.Zero;
        await model.CheckOnRefreshAsync();

        Assert.Equal(3, http.Requests.Count);
    }
}
