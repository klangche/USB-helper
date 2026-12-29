using System.Net;
using System.Security.Cryptography;
using System.Text;
using UsbHelper.App.Tests.Licensing;
using UsbHelper.App.Update;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.Diagnostics;

namespace UsbHelper.App.Tests.Update;

/// <summary>The update popup (#123, #131): checked after start, never blocking it, with both choices and Skip.</summary>
public sealed class UpdateViewModelTests : IDisposable
{
    private readonly string parent = Directory.CreateTempSubdirectory("usbhelper-update-vm-tests-").FullName;
    private readonly string app;
    private readonly EventLog log = new();
    private readonly List<string> restarted = [];
    private readonly List<Uri> opened = [];

    public UpdateViewModelTests()
    {
        app = Path.Combine(parent, "USB-helper");
        Directory.CreateDirectory(app);
    }

    public void Dispose() => Directory.Delete(parent, recursive: true);

    private static string Download(string tag, string file = "zip") =>
        $"https://github.com/klangche/USB-helper/releases/download/{tag}/usb-helper-{tag[1..]}-windows-x64.{file}";

    private static string ReleaseJson(string tag, bool prerelease) =>
        $$"""
        {"tag_name":"{{tag}}","draft":false,"prerelease":{{(prerelease ? "true" : "false")}},"assets":[
          {"name":"usb-helper-{{tag[1..]}}-windows-x64.zip","browser_download_url":"{{Download(tag)}}"},
          {"name":"usb-helper-{{tag[1..]}}-windows-x64.zip.sha256","browser_download_url":"{{Download(tag)}}.sha256"},
          {"name":"usb-helper-{{tag[1..]}}-windows-x64.msi","browser_download_url":"{{Download(tag, "msi")}}"},
          {"name":"usb-helper-{{tag[1..]}}-windows-x64.msi.sha256","browser_download_url":"{{Download(tag, "msi")}}.sha256"}]}
        """;

    // GitHub with stable 0.6.0 and beta 0.7.0-beta.1, each with its zip; answers once the gate opens.
    internal static FakeHttp GitHub(Task? gate = null, bool badChecksum = false)
    {
        var stableZip = Encoding.UTF8.GetBytes("zip 0.6.0");
        var betaZip = Encoding.UTF8.GetBytes("zip 0.7.0-beta.1");
        var files = new Dictionary<string, string>
        {
            [UpdateCheck.ReleasesUrl] = $"[{ReleaseJson("v0.7.0-beta.1", true)},{ReleaseJson("v0.6.0", false)}]",
            [UpdateCheck.LatestUrl] = ReleaseJson("v0.6.0", false),
        };
        var binary = new Dictionary<string, byte[]>
        {
            [Download("v0.6.0")] = stableZip,
            [Download("v0.6.0") + ".sha256"] = Checksum(badChecksum ? betaZip : stableZip),
            [Download("v0.7.0-beta.1")] = betaZip,
            [Download("v0.7.0-beta.1") + ".sha256"] = Checksum(betaZip),
            [Download("v0.6.0", "msi")] = StableMsi,
            [Download("v0.6.0", "msi") + ".sha256"] = Checksum(badChecksum ? betaZip : StableMsi),
        };
        return new FakeHttp(async (request, cancel) =>
        {
            if (gate != null)
            {
                await gate.WaitAsync(cancel);
            }
            var url = request.RequestUri!.ToString();
            return files.TryGetValue(url, out var json)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") }
                : binary.TryGetValue(url, out var bytes)
                    ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) }
                    : new HttpResponseMessage(HttpStatusCode.NotFound);
        });
    }

    private static readonly byte[] StableMsi = Encoding.UTF8.GetBytes("msi 0.6.0");

    private static byte[] Checksum(byte[] zip) => Encoding.ASCII.GetBytes($"{Convert.ToHexStringLower(SHA256.HashData(zip))}  x.zip\n");

    // Unlocked, so betas are offered (#246).
    private static SettingsViewModel Unlocked()
    {
        var entitlements = new FakeEntitlements();
        entitlements.SetPro(true);
        var settings = new SettingsViewModel();
        settings.Gate(entitlements);
        return settings;
    }

    private UpdateViewModel Model(FakeHttp http, string current = "0.5.0") =>
        new(http.Client(), current, UpdateKind.Portable, app, restarted.Add, opened.Add, log, TimeSpan.FromSeconds(60), Unlocked());

    // An app installed by the .msi (#124): it downloads into this folder and hands the .msi to restart.
    private UpdateViewModel MsiModel(FakeHttp http) =>
        new(http.Client(), "0.5.0", UpdateKind.Msi, Path.Combine(parent, "download"), restarted.Add, opened.Add, log, TimeSpan.FromSeconds(60), Unlocked());

    [Fact]
    public async Task AnMsiInstallDownloadsTheVerifiedMsiAndRunsIt()
    {
        var model = MsiModel(GitHub());
        await model.CheckAsync();

        await model.InstallAsync(stable: true);

        var msi = Path.Combine(parent, "download", "usb-helper-0.6.0-windows-x64.msi");
        // At 100% nothing restarts by itself: the user presses "Update and restart", and can still cancel.
        Assert.Empty(restarted);
        Assert.True(model.IsReady);
        Assert.True(model.CanCancel);
        // The same button that started the download now reads "Update and restart"; there is no extra button.
        Assert.Equal("Update and restart", model.StableText);
        Assert.True(model.CanPick);
        model.UpdateToStable.Execute(null);
        Assert.Equal([msi], restarted);
        Assert.Equal("msi 0.6.0", File.ReadAllText(msi));
        Assert.Equal($"Installing {msi}", log.Entries[^1].Text);
        // The installed app is never unzipped next to itself.
        Assert.Equal(["USB-helper", "download"], Directory.GetDirectories(parent).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task TheStableButtonIsDisabledWhileItDownloads()
    {
        var slow = MsiModel(GitHub());
        var seen = new List<bool>();
        slow.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(UpdateViewModel.IsBusy))
            {
                seen.Add(slow.CanPickStable);
            }
        };
        await slow.CheckAsync();
        await slow.InstallAsync(stable: true);

        // Off as the download starts, on again once it is ready.
        Assert.False(seen[0]);
        Assert.True(slow.CanPickStable);
    }

    [Fact]
    public async Task EachUpdateStepIsShownOnTheStrip()
    {
        // #633: searching, found, downloaded and installing each mark the aliveness strip.
        var steps = new List<string>();
        var model = MsiModel(GitHub());
        model.Step = steps.Add;
        await model.CheckAsync();
        await model.InstallAsync(stable: true);
        Assert.Equal(["Searching for updates", "Update found", "Update downloaded"], steps);
        model.RestartNow.Execute(null);

        Assert.Equal(["Searching for updates", "Update found", "Update downloaded", "Installing update"], steps);
    }

    [Fact]
    public async Task ALockedBetaIsOnlyASearchOnTheStrip()
    {
        // Only a beta is newer, and betas are locked: nothing is offered, so nothing is found.
        var steps = new List<string>();
        var model = new UpdateViewModel(GitHub().Client(), "0.6.0", UpdateKind.Portable, app, restarted.Add, opened.Add, log, TimeSpan.FromSeconds(60)) { Step = steps.Add };
        await model.CheckAsync();

        Assert.Equal(["Searching for updates", "No update found"], steps);
    }

    [Fact]
    public async Task NoUpdateIsOnlyASearchOnTheStrip()
    {
        var steps = new List<string>();
        var model = Model(GitHub(), current: "0.7.0");
        model.Step = steps.Add;
        await model.CheckAsync();

        Assert.Equal(["Searching for updates", "No update found"], steps);
    }

    [Fact]
    public async Task AnMsiInstallKeepsTheInstalledVersionsMsiAndRemovesOlderOnes()
    {
        // #222: Windows Installer needs the installed version's .msi (0.5.0, running) to remove it during the upgrade and
        // at an uninstall from Apps; deleting it made both ask for a network location. Older ones (about 80 MB) go.
        var download = Path.Combine(parent, "download");
        Directory.CreateDirectory(download);
        File.WriteAllText(Path.Combine(download, "usb-helper-0.4.0-windows-x64.msi"), "msi 0.4.0");
        File.WriteAllText(Path.Combine(download, "usb-helper-0.5.0-windows-x64.msi"), "msi 0.5.0");
        var model = MsiModel(GitHub());
        await model.CheckAsync();

        await model.InstallAsync(stable: true);

        Assert.Equal(["usb-helper-0.5.0-windows-x64.msi", "usb-helper-0.6.0-windows-x64.msi"],
            Directory.GetFiles(download).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Equal("msi 0.5.0", File.ReadAllText(Path.Combine(download, "usb-helper-0.5.0-windows-x64.msi")));
    }

    [Fact]
    public async Task AnMsiWithABadChecksumIsDeletedAndNotRun()
    {
        var model = MsiModel(GitHub(badChecksum: true));
        await model.CheckAsync();

        await model.InstallAsync(stable: true);

        Assert.Empty(restarted);
        Assert.Empty(Directory.GetFiles(Path.Combine(parent, "download")));
        Assert.StartsWith("The update could not be installed: usb-helper-0.6.0-windows-x64.msi does not match its SHA-256.", model.Status);
    }

    [Fact]
    public async Task TheCheckRunsInTheBackgroundAndShowsNothingUntilItHasAnAnswer()
    {
        var gate = new TaskCompletionSource();
        var model = Model(GitHub(gate.Task));

        var check = model.CheckAsync();

        // The window is up and usable while GitHub has not answered.
        Assert.False(check.IsCompleted);
        Assert.False(model.IsOffered);

        gate.SetResult();
        await check;

        Assert.True(model.IsOffered);
        Assert.Equal("0.5.0", model.CurrentVersion);
        Assert.Equal("0.6.0\n0.7.0-beta.1 (test build)", model.NewVersions);
        Assert.Equal("Update to stable 0.6.0", model.StableText);
        Assert.Equal(["Update to beta 0.7.0-beta.1 (test build)"], model.BetaChoices.Select(choice => choice.Text));
        Assert.Contains("Update check: stable 0.6.0 and beta 0.7.0-beta.1 are newer than 0.5.0", log.Entries.Select(entry => entry.Text));
    }

    [Fact]
    public async Task OnlyTheNewerChoiceIsOffered()
    {
        var model = Model(GitHub(), current: "0.6.0");

        await model.CheckAsync();

        Assert.True(model.IsOffered);
        Assert.Null(model.StableText);
        Assert.Equal(["Update to beta 0.7.0-beta.1 (test build)"], model.BetaChoices.Select(choice => choice.Text));
    }

    [Fact]
    public async Task EachBetaLineHasItsOwnChoice()
    {
        // #511: 0.7.x from dev next to 0.6.x of the last release; each choice takes its own release.
        var json = new Dictionary<string, string>
        {
            [UpdateCheck.ReleasesUrl] = $"[{ReleaseJson("v0.7.0-beta.1", true)},{ReleaseJson("v0.6.1-beta.2", true)},{ReleaseJson("v0.6.0", false)}]",
            [UpdateCheck.LatestUrl] = ReleaseJson("v0.6.0", false),
        };
        var model = Model(new FakeHttp((request, _) => Task.FromResult(
            json.TryGetValue(request.RequestUri!.ToString(), out var body)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") }
                : new HttpResponseMessage(HttpStatusCode.NotFound))),
            current: "0.6.0");

        await model.CheckAsync();

        Assert.Equal(["Update to beta 0.7.0-beta.1 (test build)", "Update to beta 0.6.1-beta.2 (test build)"], model.BetaChoices.Select(choice => choice.Text));
        model.BetaChoices[1].Choose.Execute(null);
        Assert.Equal(["https://github.com/klangche/USB-helper/releases/tag/v0.6.1-beta.2"], opened.Select(uri => uri.ToString()));
    }

    [Fact]
    public async Task UpToDateShowsNothing()
    {
        var model = Model(GitHub(), current: "0.7.0-beta.1");

        await model.CheckAsync();

        Assert.False(model.IsOffered);
        Assert.StartsWith("Update check: 0.7.0-beta.1 is up to date", log.Entries[^1].Text);
    }

    [Fact]
    public async Task TheStripSaysWhenNothingNewerWasFound()
    {
        var steps = new List<string>();
        var model = Model(GitHub(), current: "0.7.0-beta.1");
        model.Step = steps.Add;

        await model.CheckAsync();

        Assert.Equal(["Searching for updates", "No update found"], steps);
    }

    [Fact]
    public async Task TheStripSaysWhenTheCheckFailed()
    {
        var steps = new List<string>();
        var model = Model(new FakeHttp((_, _) => throw new HttpRequestException("No such host is known.")));
        model.Step = steps.Add;

        await model.CheckAsync();

        Assert.Equal(["Searching for updates", "Update check failed"], steps);
    }

    [Fact]
    public async Task OfflineShowsNothingAndIsLogged()
    {
        var model = Model(new FakeHttp((_, _) => throw new HttpRequestException("No such host is known.")));

        await model.CheckAsync();

        Assert.False(model.IsOffered);
        Assert.Equal("Update check skipped: No such host is known.", log.Entries[^1].Text);
    }

    [Fact]
    public async Task CheckingFromTheMenuWhenUpToDateSaysSo()
    {
        var model = Model(GitHub(), current: "0.7.0-beta.1");

        await model.CheckAsync(fromMenu: true);

        Assert.True(model.IsOffered);
        Assert.Equal("USB-helper 0.7.0-beta.1 is up to date.", model.Message);
        Assert.Null(model.StableText);
        Assert.Empty(model.BetaChoices);
        Assert.Equal("OK", model.CloseText);

        model.Skip.Execute(null);

        Assert.False(model.IsOffered);
    }

    [Theory]
    [InlineData("0.7.0-beta.1", "USB-helper 0.7.0-beta.1 is a beta. New betas are offered only when USB-helper is unlocked with a code. Full releases are offered without one.")]
    [InlineData("9.0.0", "USB-helper 9.0.0 is up to date.")]
    public async Task ALockedBetaSaysWhyNoNewerBetaIsOffered(string current, string expected)
    {
        var model = new UpdateViewModel(GitHub().Client(), current, UpdateKind.Portable, app, restarted.Add, opened.Add, log, TimeSpan.FromSeconds(60));

        await model.CheckAsync(fromMenu: true);

        Assert.Equal(expected, model.Message);
    }

    [Fact]
    public async Task ALockedBetaIsStillOfferedTheFullRelease()
    {
        var model = new UpdateViewModel(GitHub().Client(), "0.6.0-beta.1", UpdateKind.Portable, app, restarted.Add, opened.Add, log, TimeSpan.FromSeconds(60));

        await model.CheckAsync();

        Assert.True(model.CanPickStable);
        Assert.Empty(model.BetaChoices);
    }

    [Fact]
    public async Task ALateStartUpCheckWithNothingNewerKeepsTheMenusNotice()
    {
        // The start-up check's first request waits at the gate; the menu's check, started meanwhile, answers at once.
        var gate = new TaskCompletionSource();
        var github = GitHub();
        var requests = 0;
        var http = new FakeHttp(async (request, cancel) =>
        {
            if (Interlocked.Increment(ref requests) <= 1)
            {
                await gate.Task.WaitAsync(cancel);
            }
            return await github.Client().SendAsync(new HttpRequestMessage(request.Method, request.RequestUri), cancel);
        });
        var model = Model(http, current: "0.7.0-beta.1");

        var startUp = model.CheckAsync();
        await model.CheckAsync(fromMenu: true);
        gate.SetResult();
        await startUp;

        Assert.True(model.IsOffered);
        Assert.Equal("USB-helper 0.7.0-beta.1 is up to date.", model.Message);
    }

    [Fact]
    public async Task CheckingFromTheMenuOfflineSaysTheCheckFailed()
    {
        var model = Model(new FakeHttp((_, _) => throw new HttpRequestException("No such host is known.")));

        await model.CheckAsync(fromMenu: true);

        Assert.True(model.IsOffered);
        Assert.Equal("The update check failed: No such host is known.", model.Message);
        Assert.Equal("OK", model.CloseText);
    }

    [Fact]
    public async Task CheckingFromTheMenuOffersNewerReleasesAsAtStart()
    {
        var model = Model(GitHub());

        model.CheckNow.Execute(null);
        await model.Checking;

        Assert.True(model.IsOffered);
        Assert.Equal("0.5.0", model.CurrentVersion);
        Assert.Equal("0.6.0\n0.7.0-beta.1 (test build)", model.NewVersions);
        Assert.Equal("Update to stable 0.6.0", model.StableText);
        Assert.Equal("Skip", model.CloseText);
    }

    [Fact]
    public async Task SkipHidesTheNotice()
    {
        var model = Model(GitHub());
        await model.CheckAsync();

        model.Skip.Execute(null);

        Assert.False(model.IsOffered);
        Assert.Empty(restarted);
        Assert.Equal("Update skipped", log.Entries[^1].Text);
    }

    [Fact]
    public async Task APortableAppOpensTheReleasePageInsteadOfDownloading()
    {
        var github = GitHub();
        var model = Model(github);
        await model.CheckAsync();
        Assert.Equal("Opens the release page in your browser: download the new zip there.", model.Note);

        await model.InstallAsync(stable: false);

        Assert.Equal([new Uri("https://github.com/klangche/USB-helper/releases/tag/v0.7.0-beta.1")], opened);
        Assert.Empty(restarted);
        Assert.DoesNotContain(github.Requests, url => url.ToString().Contains("/releases/download/", StringComparison.Ordinal));
        Assert.False(model.IsOffered); // the popup closes; this version keeps running
        Assert.Equal("Opened the release page of 0.7.0-beta.1", log.Entries[^1].Text);
    }

    // GitHub with beta 0.7.0-beta.1 and its macOS .dmg.
    private static FakeHttp MacOsGitHub()
    {
        var tag = "v0.7.0-beta.1";
        var dmg = $"https://github.com/klangche/USB-helper/releases/download/{tag}/usb-helper-0.7.0-beta.1-macos-universal.dmg";
        var release = $$"""{"tag_name":"{{tag}}","draft":false,"prerelease":true,"assets":[{"name":"usb-helper-0.7.0-beta.1-macos-universal.dmg","browser_download_url":"{{dmg}}"},{"name":"usb-helper-0.7.0-beta.1-macos-universal.dmg.sha256","browser_download_url":"{{dmg}}.sha256"}]}""";
        var image = Encoding.UTF8.GetBytes("dmg 0.7.0-beta.1");
        return new FakeHttp((request, _) => Task.FromResult(request.RequestUri!.ToString() switch
        {
            UpdateCheck.ReleasesUrl => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent($"[{release}]", Encoding.UTF8, "application/json") },
            var url when url == dmg => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(image) },
            var url when url == dmg + ".sha256" => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Checksum(image)) },
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        }));
    }

    [Fact]
    public async Task AMacOsAppDownloadsAndVerifiesTheDmgAndInstallsIt()
    {
        var download = Path.Combine(parent, "download");
        var model = new UpdateViewModel(MacOsGitHub().Client(), "0.6.0", UpdateKind.MacOs, download, restarted.Add, opened.Add, log, TimeSpan.FromSeconds(60), Unlocked());
        await model.CheckAsync();
        Assert.Null(model.Note); // like the .msi: no steps for the user

        await model.InstallAsync(stable: false);

        var dmg = Path.Combine(download, "usb-helper-0.7.0-beta.1-macos-universal.dmg");
        Assert.Empty(restarted);
        model.RestartNow.Execute(null);
        Assert.Equal([dmg], restarted);
        Assert.Equal("dmg 0.7.0-beta.1", File.ReadAllText(dmg));
        Assert.Empty(opened);
        Assert.Empty(Directory.GetFiles(app)); // the running app is never touched; the script replaces it after it quits
    }

    [Fact]
    public async Task AMacOsInstallThatFailedAfterTheAppQuitIsShownWhenTheUpdateIsOfferedAgain()
    {
        var model = new UpdateViewModel(MacOsGitHub().Client(), "0.6.0", UpdateKind.MacOs, Path.Combine(parent, "download"), restarted.Add, opened.Add, log,
            TimeSpan.FromSeconds(60), Unlocked(), lastFailure: "the downloaded .dmg could not be opened");

        await model.CheckAsync();

        Assert.True(model.IsOffered);
        Assert.Contains("the downloaded .dmg could not be opened", model.Status);
    }

    [Fact]
    public async Task AMacOsAppThatCannotReplaceItselfOpensTheReleasePageAndExplainsHowToReplaceTheApp()
    {
        var github = MacOsGitHub();
        var model = new UpdateViewModel(github.Client(), "0.6.0", UpdateKind.MacOs, app, restarted.Add, opened.Add, log, TimeSpan.FromSeconds(60), Unlocked(),
            cannotInstall: "/Applications is not writable");
        await model.CheckAsync();
        Assert.Contains("cannot update itself where it is now", model.Note);
        Assert.Contains("browser: quit USB-helper", model.Note);
        Assert.Contains("drag USB-helper.app to Applications", model.Note);

        await model.InstallAsync(stable: false);

        Assert.Equal([new Uri("https://github.com/klangche/USB-helper/releases/tag/v0.7.0-beta.1")], opened);
        Assert.Empty(restarted);
        Assert.DoesNotContain(github.Requests, url => url.ToString().Contains("/releases/download/", StringComparison.Ordinal));
        Assert.Empty(Directory.GetFiles(app));
        Assert.False(model.IsOffered);
    }

    // #489: Cancel stops a running download; nothing is installed, the partial file is gone, and the choices work again.
    [Fact]
    public async Task CancelStopsTheDownloadAndThisVersionKeepsRunning()
    {
        var started = new TaskCompletionSource();
        var github = GitHub();
        var http = new FakeHttp(async (request, cancel) =>
        {
            if (request.RequestUri!.ToString() == Download("v0.6.0", "msi"))
            {
                started.TrySetResult();
                await Task.Delay(Timeout.Infinite, cancel); // a download that does not finish by itself
            }
            return await github.Client().SendAsync(new HttpRequestMessage(request.Method, request.RequestUri), cancel);
        });
        var folder = Path.Combine(parent, "download");
        var model = new UpdateViewModel(http.Client(), "0.5.0", UpdateKind.Msi, folder, restarted.Add, opened.Add, log, TimeSpan.FromSeconds(60), Unlocked());
        await model.CheckAsync();

        var install = model.InstallAsync(stable: true);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.True(model.IsBusy);
        Assert.True(model.CanCancel);
        model.Cancel.Execute(null);
        await install.WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Empty(restarted);
        Assert.False(model.IsBusy);
        Assert.False(model.CanCancel);
        Assert.True(model.CanChoose);
        Assert.True(model.IsOffered);
        Assert.Equal("The update was cancelled. This version keeps running.", model.Status);
        Assert.Equal("Update to 0.6.0 cancelled", log.Entries[^1].Text);
        Assert.Empty(Directory.GetFiles(folder, "*.msi"));
        // Cancel with nothing running does nothing.
        model.Cancel.Execute(null);
        Assert.False(model.IsBusy);
    }

    [Fact]
    public async Task CancelAfterTheDownloadDeletesTheFileAndNothingRestarts()
    {
        var model = MsiModel(GitHub());
        await model.CheckAsync();
        await model.InstallAsync(stable: true);
        var msi = Path.Combine(parent, "download", "usb-helper-0.6.0-windows-x64.msi");

        model.Cancel.Execute(null);

        Assert.Empty(restarted);
        Assert.False(model.IsReady);
        Assert.True(model.CanChoose);
        Assert.False(File.Exists(msi));
        model.RestartNow.Execute(null);
        Assert.Empty(restarted);
    }

    [Fact]
    public async Task AnMsiInstallHasNoNote()
    {
        var model = MsiModel(GitHub());
        await model.CheckAsync();

        Assert.Null(model.Note);
    }
}
