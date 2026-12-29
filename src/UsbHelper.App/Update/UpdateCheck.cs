using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace UsbHelper.App.Update;

/// <summary>
/// A release the app can update to: its zip, .msi, macOS .dmg or Linux AppImage (<see cref="UpdateKind"/>), that file's SHA-256
/// (a file next to it; for the AppImage, the one GitHub lists for it), and its page on
/// GitHub, which the portable and macOS apps open instead of downloading (#131).
/// </summary>
public sealed record Release(string Version, Uri Download, Uri? Checksum, Uri Page, string? Sha256 = null);

/// <summary>
/// The newest stable release, only when newer than this version; the newest beta of each release line X.Y, newest line
/// first, each only when newer than this version and than the newest stable release (#511), so never a downgrade; the log
/// line; and why the check was skipped, when it was.
/// </summary>
public sealed record UpdateCheckResult(Release? Stable, IReadOnlyList<Release> Betas, string Log, string? SkippedBecause = null);

/// <summary>
/// Asks GitHub Releases (no token) for the newest stable release and the newest beta after every start (#111, #123). It never
/// throws: no network, no answer in time, a GitHub error or an unexpected answer each skip the check, with the reason
/// in the log line.
/// </summary>
public static class UpdateCheck
{
    /// <summary>
    /// The newest 100 releases (GitHub's most per page), for the newest beta of each line (and a stable one, if it is among
    /// them): enough that a newer line's betas do not push an older line's out (#511).
    /// </summary>
    public const string ReleasesUrl = "https://api.github.com/repos/klangche/USB-helper/releases?per_page=100";

    /// <summary>The newest stable release, however many betas came after it; 404 while there is none.</summary>
    public const string LatestUrl = "https://api.github.com/repos/klangche/USB-helper/releases/latest";

    /// <summary>
    /// The release list as a file, written by the workflows that publish (release/version-list.sh): raw.githubusercontent.com
    /// does not count against the API's 60 requests an hour from one internet address (#1404). The API is the fallback.
    /// </summary>
    public const string VersionsUrl = "https://raw.githubusercontent.com/klangche/USB-helper/versions/releases.json";

    /// <summary>How long an automatic check uses the saved answer of the last one instead of asking again (#1404).</summary>
    public static readonly TimeSpan CheckInterval = TimeSpan.FromHours(1);

    public static string NextTo(string settingsPath) => Path.Combine(Path.GetDirectoryName(settingsPath)!, "releases-checked.json");

    // Every file of a release is under this: a version file naming any other address is not used.
    private const string Downloads = "https://github.com/klangche/USB-helper/releases/download/";

    // The version file gets this long, so that a network that drops it still leaves time to ask the API.
    private static readonly TimeSpan FileTimeout = TimeSpan.FromSeconds(4);

    // A release's page is this plus its tag.
    private const string ReleasePages = "https://github.com/klangche/USB-helper/releases/tag/";

    /// <summary>
    /// A client that asks for compressed answers: the release list is megabytes of repeating JSON, about a tenth of that
    /// compressed (#1386).
    /// </summary>
    public static HttpClient Client() => new(new HttpClientHandler { AutomaticDecompression = System.Net.DecompressionMethods.All });

    /// <param name="kind">Which asset a release must have to count: the zip, the .msi for an .msi install, or the .dmg on macOS.</param>
    /// <param name="saved">The file that keeps the last answer (#1404), or null to keep none.</param>
    /// <param name="useSaved">An automatic check: an answer saved less than <see cref="CheckInterval"/> ago is used as it is.</param>
    public static async Task<UpdateCheckResult> FindAsync(HttpClient http, string current, TimeSpan timeout, UpdateKind kind = UpdateKind.Portable,
        string? saved = null, bool useSaved = false)
    {
        using var cancel = new CancellationTokenSource(timeout);
        try
        {
            if (useSaved && saved != null && Saved(saved) is var (when, list))
            {
                using (list)
                {
                    var result = Answer([.. list.RootElement.EnumerateArray()], current, kind);
                    return result with { Log = $"{result.Log}, as checked at {when:HH:mm}" };
                }
            }
            using var file = await FromFile(http, current, cancel.Token);
            if (file != null)
            {
                var listed = file.RootElement.EnumerateArray().ToList();
                var result = Answer(listed, current, kind);
                Save(saved, listed);
                return result;
            }
            using var releases = await Get(http, ReleasesUrl, current, cancel.Token) ?? throw new HttpRequestException("GitHub has no release list");
            var all = releases.RootElement.EnumerateArray().ToList();
            // A stable release in the list is newer than any outside it, so "latest" is asked only without one: GitHub
            // counts every request against an hourly limit. Both within the one timeout.
            using var stable = all.Any(release => !release.GetProperty("draft").GetBoolean() && !release.GetProperty("prerelease").GetBoolean())
                ? null
                : await Get(http, LatestUrl, current, cancel.Token);
            List<JsonElement> answered = stable == null ? all : [.. all, stable.RootElement];
            var answer = Answer(answered, current, kind);
            Save(saved, answered);
            return answer;
        }
        catch (GitHubException e)
        {
            return Skipped(e.Answer.Reason, e.Answer.Logged);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            return Skipped($"no answer within {timeout.TotalSeconds.ToString("0.#", CultureInfo.InvariantCulture)} s");
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            return Skipped(e.Message);
        }
    }

    private static UpdateCheckResult Answer(List<JsonElement> releases, string current, UpdateKind kind)
    {
        (ReleaseVersion, Release)? stable = Newest(releases, prerelease: false, kind) is [var first, ..] ? first : null;
        return Compare(stable, Newest(releases, prerelease: true, kind), current);
    }

    // The version file, or null when it cannot be had (not there yet, not reachable in time, not a list of releases with
    // their files at GitHub): the API is asked then.
    private static async Task<JsonDocument?> FromFile(HttpClient http, string current, CancellationToken cancel)
    {
        using var own = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        own.CancelAfter(FileTimeout);
        JsonDocument? list = null;
        try
        {
            list = await Get(http, VersionsUrl, current, own.Token);
            if (list != null && list.RootElement.GetArrayLength() > 0
                && list.RootElement.EnumerateArray().SelectMany(release => release.GetProperty("assets").EnumerateArray())
                    .All(asset => Download(asset).AbsoluteUri.StartsWith(Downloads, StringComparison.Ordinal)))
            {
                return list;
            }
        }
        catch (Exception e) when (e is GitHubException or HttpRequestException or IOException or JsonException
            or InvalidOperationException or KeyNotFoundException or FormatException
            || (e is OperationCanceledException && !cancel.IsCancellationRequested))
        {
            // The API is asked.
        }
        list?.Dispose();
        return null;
    }

    // The saved answer and when it was saved, while younger than CheckInterval; null when there is none to use.
    private static (DateTime When, JsonDocument List)? Saved(string path)
    {
        try
        {
            var written = File.GetLastWriteTimeUtc(path); // 1601 for a missing file
            var age = DateTime.UtcNow - written;
            return age >= TimeSpan.Zero && age < CheckInterval
                ? (written.ToLocalTime(), JsonDocument.Parse(File.ReadAllText(path)))
                : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private static void Save(string? path, List<JsonElement> releases)
    {
        if (path == null)
        {
            return;
        }
        try
        {
            File.WriteAllText(path, $"[{string.Join(',', releases.Select(release => release.GetRawText()))}]");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The next check asks again.
        }
    }

    // The answer as JSON, or null for 404 (no such release).
    private static async Task<JsonDocument?> Get(HttpClient http, string url, string current, CancellationToken cancel)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("USB-helper", current));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        using var response = await http.SendAsync(request, cancel);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
        if (!response.IsSuccessStatusCode)
        {
            throw new GitHubException(await GitHubAnswer.ReadAsync(response, cancel));
        }
        return await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancel), cancellationToken: cancel);
    }

    private sealed class GitHubException(GitHubAnswer answer) : Exception(answer.Reason)
    {
        public GitHubAnswer Answer { get; } = answer;
    }

    private static UpdateCheckResult Skipped(string reason, string? logged = null) => new(null, [], $"Update check skipped: {logged ?? reason}", reason);

    private static UpdateCheckResult Compare((ReleaseVersion Version, Release Release)? stable, List<(ReleaseVersion Version, Release Release)> betas, string current)
    {
        var mine = ReleaseVersion.Parse(current);
        var newerStable = stable is (var s, var sr) && s.CompareTo(mine) > 0 ? sr : null;
        var newerBetas = betas.Where(beta => beta.Version.CompareTo(mine) > 0 && beta.Version.CompareTo(stable?.Version) > 0)
            .Select(beta => beta.Release).ToList();
        var betaVersions = string.Join(", ", newerBetas.Select(beta => beta.Version));
        var log = (newerStable, newerBetas.Count) switch
        {
            (null, 0) => $"Update check: {current} is up to date (newest with a SHA-256: stable {stable?.Release.Version ?? "none"}, beta {betas.FirstOrDefault().Release?.Version ?? "none"})",
            (not null, 0) => $"Update check: stable {newerStable.Version} is newer than {current}",
            (null, _) => $"Update check: beta {betaVersions} is newer than {current}",
            _ => $"Update check: stable {newerStable!.Version} and beta {betaVersions} are newer than {current}",
        };
        return new UpdateCheckResult(newerStable, newerBetas, log);
    }

    private static Uri Download(JsonElement asset) => new(asset.GetProperty("browser_download_url").GetString() ?? "");

    // The highest stable or beta version of each release line X.Y, newest line first, that is published (not a draft) and has
    // its zip, .msi, .dmg or AppImage, and that file's checksum.
    private static List<(ReleaseVersion Version, Release Release)> Newest(IEnumerable<JsonElement> releases, bool prerelease, UpdateKind kind)
    {
        var newest = new Dictionary<(int, int), (ReleaseVersion Version, Release Release)>();
        foreach (var release in releases)
        {
            if (release.GetProperty("draft").GetBoolean() || release.GetProperty("prerelease").GetBoolean() != prerelease
                || ReleaseVersion.Parse(release.GetProperty("tag_name").GetString() ?? "") is not { } version)
            {
                continue;
            }
            var fileName = kind.AssetName(version.ToString());
            var assets = release.GetProperty("assets").EnumerateArray()
                .ToDictionary(asset => asset.GetProperty("name").GetString() ?? "");
            if (!assets.TryGetValue(fileName, out var asset) || (newest.TryGetValue(version.Line, out var known) && version.CompareTo(known.Version) <= 0))
            {
                continue;
            }
            // Linux has one file per processor and no .sha256 next to it: GitHub lists each file's SHA-256 (#1096).
            string? sha256 = null;
            Uri? checksum = null;
            if (kind == UpdateKind.Linux)
            {
                if (!asset.TryGetProperty("digest", out var digest) || digest.GetString() is not { } listed
                    || !listed.StartsWith("sha256:", StringComparison.Ordinal))
                {
                    continue;
                }
                sha256 = listed["sha256:".Length..];
            }
            else if (assets.TryGetValue(fileName + ".sha256", out var sums))
            {
                checksum = Download(sums);
            }
            else
            {
                continue;
            }
            var page = new Uri($"{ReleasePages}{Uri.EscapeDataString(release.GetProperty("tag_name").GetString()!)}");
            newest[version.Line] = (version, new Release(version.ToString(), Download(asset), checksum, page, sha256));
        }
        return [.. newest.Values.OrderByDescending(line => line.Version)];
    }
}
