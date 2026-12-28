using System.Net;
using System.Text;
using UsbHelper.App.Settings;
using UsbHelper.App.Standards;
using UsbHelper.App.Tests.Update;
using UsbHelper.App.Update;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.Database;
using UsbHelper.Core.Diagnostics;

namespace UsbHelper.App.Tests;

/// <summary>The one file of the USB standards page (owner 2026-12-27): what is built in, what is refused and how it updates.</summary>
// Not beside the page's own tests: a download changes what every page shows.
[Collection("Headless")]
public class StandardsContentTests
{
    private static string Root()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder != null && !File.Exists(Path.Combine(folder.FullName, "UsbHelper.slnx")))
        {
            folder = folder.Parent;
        }
        return folder?.FullName ?? throw new InvalidOperationException("UsbHelper.slnx not found");
    }

    // The built-in copy is the database branch's file, byte for byte: never a second version.
    [Fact]
    public void TheBuiltInCopyIsTheDatabaseBranchFile()
    {
        var folder = Path.Combine(Root(), "database", "standards");
        var onDisk = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .ToDictionary(path => Path.GetRelativePath(folder, path).Replace('\\', '/'), File.ReadAllBytes);
        var builtIn = StandardsContent.Embedded().Files;

        Assert.Equal(onDisk.Keys.Order(), builtIn.Keys.Order());
        Assert.All(onDisk, file => Assert.Equal(file.Value, builtIn[file.Key]));
        Assert.DoesNotContain(Directory.EnumerateFiles(Path.Combine(Root(), "src"), StandardsContent.FileName, SearchOption.AllDirectories), _ => true);
    }

    private const string Good = """
        format: 1
        sections:
        - group: G
          name: N
          title: T
          sources: {USB: "https://www.usb.org/"}
          blocks:
          - table: {columns: "*,*", rows: [[a, b]]}
          - parts: {per row: 1, items: [{title: P, picture: p, width: 100}]}
        """;

    private static Dictionary<string, byte[]> Files(string yaml) =>
        new() { [StandardsContent.FileName] = Encoding.UTF8.GetBytes(yaml), ["pictures/p.webp"] = [1] };

    [Fact]
    public void AGoodFileIsRead() => Assert.Single(StandardsContent.Read(Files(Good)).Sections);

    [Theory]
    [InlineData("title: T", "titel: T")]
    [InlineData("sources: {USB: \"https://www.usb.org/\"}", "sources: {}")]
    [InlineData("https://www.usb.org/", "http://www.usb.org/")]
    [InlineData("picture: p,", "picture: missing,")]
    [InlineData("[[a, b]]", "[[a]]")]
    [InlineData("- table:", "- chart:")]
    [InlineData("format: 1", "format: 2")]
    public void ABrokenFileIsRefused(string from, string to) =>
        Assert.Throws<InvalidDataException>(() => StandardsContent.Read(Files(Good.Replace(from, to))));

    // A newer page on the database branch is downloaded, without the sources it is made with, and shows at the next start.
    [Fact]
    public async Task ANewerPageIsDownloadedShownAndKept()
    {
        const string Sha = "0123456789012345678901234567890123456789";
        var web = new FakeHttp((request, _) =>
        {
            var url = request.RequestUri!.ToString();
            var body = url.Contains("/commits?", StringComparison.Ordinal)
                ? "[{\"sha\":\"" + Sha + "\",\"commit\":{\"committer\":{\"date\":\"2026-12-28T00:00:00Z\"}}}]"
                : url.Contains("/git/trees/", StringComparison.Ordinal)
                    ? """{"tree":[{"type":"blob","path":"standards/usb-standards.yaml"},{"type":"blob","path":"standards/pictures/p.webp"},{"type":"blob","path":"standards/source/cable-render.py"}]}"""
                    : url.EndsWith(".yaml", StringComparison.Ordinal) ? Good : "x";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
        });
        var folder = Directory.CreateTempSubdirectory().FullName;
        var builtIn = new DatabaseVersion(new string('a', 40), new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero), BuiltIn: true);
        var log = new EventLog();
        var shown = StandardsContent.Current;
        try
        {
            var settings = SettingsViewModel.Load(new SettingsFile(Path.Combine(folder, "settings.json")), log);
            await new StandardsUpdate(web.Client(), "1.0.0", Path.Combine(folder, "cache"), log, TimeSpan.FromSeconds(10), settings, builtIn).CheckAsync();

            Assert.Equal("N", Assert.Single(StandardsContent.Current.Sections).Name); // at once
            // The log says where it came from, and a second check says it is current (owner 2026-12-28).
            var update = new StandardsUpdate(web.Client(), "1.0.0", Path.Combine(folder, "cache"), log, TimeSpan.FromSeconds(10), settings, builtIn);
            await update.CheckAsync();
            var lines = log.Entries.Select(entry => entry.Text).ToList();
            Assert.Contains(lines, line => line.Contains("USB standards page updated from source (GitHub 0123456, 2026-12-28)", StringComparison.Ordinal));
            Assert.Contains(lines, line => line.Contains("is up to date (newest on GitHub: 0123456, 2026-12-28)", StringComparison.Ordinal));
            Assert.Equal("N", Assert.Single(StandardsUpdate.LoadAtStart(Path.Combine(folder, "cache"), builtIn).Sections).Name);
            Assert.DoesNotContain(web.Requests, url => url.AbsolutePath.Contains("source", StringComparison.Ordinal));
        }
        finally
        {
            StandardsContent.Current = shown;
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void ADamagedDownloadGivesTheBuiltInPageAndIsFetchedAgain()
    {
        var folder = Directory.CreateTempSubdirectory().FullName;
        var sha = new string('b', 40);
        try
        {
            Directory.CreateDirectory(Path.Combine(folder, sha));
            File.WriteAllText(Path.Combine(folder, sha, StandardsContent.FileName), "format: 1\nsections: [");
            File.WriteAllText(Path.Combine(folder, "current"), new DatabaseVersion(sha, DateTimeOffset.UtcNow, BuiltIn: false).Format());

            Assert.NotEmpty(StandardsUpdate.LoadAtStart(folder, builtIn: null).Sections);
            Assert.False(File.Exists(Path.Combine(folder, "current")));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    // The weekly cleanup never deletes the branch that holds the page (owner 2026-12-27).
    [Fact]
    public void TheBranchCleanupKeepsTheDatabaseBranch()
    {
        var workflow = File.ReadAllText(Path.Combine(Root(), ".github", "workflows", "cleanup-branches.yml"));
        Assert.Matches(@"case ""\$branch"" in [^)]*\|database\|[^)]*\) continue", workflow);
    }
}
