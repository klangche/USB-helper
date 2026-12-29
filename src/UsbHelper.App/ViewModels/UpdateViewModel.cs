using System.Globalization;
using UsbHelper.App.Resources;
using UsbHelper.App.Update;
using UsbHelper.Core.Diagnostics;

namespace UsbHelper.App.ViewModels;

/// <summary>
/// The update popup (#123, #131): shown while <see cref="IsOffered"/>. <see cref="CheckAsync"/> runs after the window
/// shows and never blocks it; when a newer stable release or beta exists, the popup offers each with "Skip". Help > Check
/// for updates (<see cref="CheckNow"/>) runs it again and also says when there is nothing newer or the check failed. A
/// picked release: an .msi install downloads and verifies the .msi (#124), and the macOS app the .dmg (#450), and keeps it until the user presses "Update and restart", which hands it to
/// <paramref name="restart"/>; the portable app, and a macOS app that cannot replace itself, open the release's page in the
/// browser and do not download or replace themselves (#131, #163).
/// </summary>
/// <param name="current">This app's version.</param>
/// <param name="kind">How this app was installed: which release asset it takes.</param>
/// <param name="folder">
/// The folder the .msi or .dmg is downloaded to (Msi and macOS). The .msi is kept there: Windows Installer may need
/// the installed version's .msi again to remove it, at the next update or an uninstall from Apps (#222).
/// </param>
/// <param name="restart">Installs the given .msi or .dmg and closes this app (Msi and macOS).</param>
/// <param name="openPage">Opens a release page in the browser (portable, or macOS when it cannot replace itself).</param>
/// <param name="settings">Whether to check at start and to offer betas (#126, only while unlocked: #246); the defaults when null.</param>
/// <param name="cannotInstall">Why this app cannot replace itself (macOS, #450), or null: then a choice opens the release page.</param>
/// <param name="saved">The file that keeps the last check's answer, so automatic checks ask at most hourly (#1404); null keeps none.</param>
/// <param name="lastFailure">Why the last install failed after the app quit (#450), or null: shown when an update is offered again.</param>
public sealed class UpdateViewModel(
    HttpClient http, string current, UpdateKind kind, string folder, Action<string> restart, Action<Uri> openPage, EventLog log,
    TimeSpan timeout, SettingsViewModel? settings = null, string? cannotInstall = null,
    string? lastFailure = null, string? saved = null)
    : ObservableObject
{
    private readonly bool opensReleasePage = kind.OpensReleasePage() || cannotInstall != null;

    private readonly SettingsViewModel settings = settings ?? new SettingsViewModel();

    // A whole update download (about 80 MB): ends one that stalls, leaves time for a slow line.
    private static readonly TimeSpan DownloadTimeout = TimeSpan.FromMinutes(10);

    private UpdateCheckResult? found;
    private bool isOffered;
    private bool isBusy;
    private string? status;

    // The downloaded and verified file, waiting for the user to press "Update and restart"; null when none waits.
    private string? readyFile;
    private Release? readyRelease;

    // The running download (#489), so Cancel can stop it; null when none runs. Cancel sets cancelled, so the download's
    // own timeout still reads as a failure.
    private CancellationTokenSource? downloading;
    private bool cancelled;
    private string message = "";
    private string closeText = Strings.UpdateSkip;

    /// <summary>Shows an update step on the aliveness strip (#633): searching, found, downloaded, installing.</summary>
    public Action<string>? Step { get; set; }

    public bool IsOffered
    {
        get => isOffered;
        private set => SetField(ref isOffered, value);
    }

    /// <summary>True while a download runs: the choices are disabled.</summary>
    public bool IsBusy
    {
        get => isBusy;
        private set
        {
            if (SetField(ref isBusy, value))
            {
                OnPropertyChanged(nameof(CanChoose));
                OnPropertyChanged(nameof(CanPick));
                OnPropertyChanged(nameof(CanPickStable));
                OnPropertyChanged(nameof(CanCancel));
            }
        }
    }

    public bool CanChoose => !IsBusy && !IsReady;

    /// <summary>The release buttons work unless a download runs; once it is ready, the chosen one reads "Update and restart".</summary>
    // A single choice reads "Update" until then, so the two presses can be told apart.
    public bool CanPick => !IsBusy;

    /// <summary>True once the download has finished (100%): "Update and restart" is shown, and Cancel still works.</summary>
    public bool IsReady => readyFile != null;

    /// <summary>True while a download runs or waits for the restart: Cancel is shown (#489).</summary>
    public bool CanCancel => IsBusy || IsReady;

    /// <summary>Asked before an install, which closes the app; false leaves the app as it is (a test is running).</summary>
    public Func<Task<bool>>? MayClose { get; set; }

    /// <summary>Installs the downloaded file and closes this app; only after the user pressed it.</summary>
    public RelayCommand RestartNow => new(async () =>
    {
        // Asked here, where the app closes: the download before it stops nothing.
        if (readyFile is { } file && (MayClose == null || await MayClose()) && readyFile == file)
        {
            Step?.Invoke(Strings.AlivenessUpdateInstalling);
            log.Add($"Installing {file}");
            restart(file);
        }
    });

    /// <summary>Stops the running download (#489), or drops a finished one; the file is deleted and this version keeps running.</summary>
    public RelayCommand Cancel => new(() =>
    {
        if (downloading != null)
        {
            cancelled = true;
            downloading.Cancel();
        }
        else if (readyFile is { } file)
        {
            SetReady(null, null);
            try
            {
                File.Delete(file);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                log.Add($"Could not delete {file}: {e.Message}");
            }
            log.Add("Update cancelled before the restart");
            Status = Strings.UpdateCancelled;
        }
    });

    private void SetReady(string? file, Release? release)
    {
        readyFile = file;
        readyRelease = release;
        OnPropertyChanged(nameof(IsReady));
        OnPropertyChanged(nameof(StableText));
        OnPropertyChanged(nameof(CanPickStable));
        OnPropertyChanged(nameof(BetaChoices));
        OnPropertyChanged(nameof(CanChoose));
        OnPropertyChanged(nameof(CanCancel));
    }

    public string Message
    {
        get => message;
        private set => SetField(ref message, value);
    }

    /// <summary>This app's version, on the row above the new one.</summary>
    public string CurrentVersion => current;

    /// <summary>Each offered release on its own line, a beta saying that it is a test build; null when nothing newer exists.</summary>
    public string? NewVersions
    {
        get
        {
            var versions = (found?.Stable is { } stable ? new[] { stable.Version } : [])
                .Concat(found?.Betas.Select(beta => string.Format(CultureInfo.CurrentCulture, Strings.UpdateTestBuild, beta.Version)) ?? [])
                .ToList();
            return versions.Count == 0 ? null : string.Join('\n', versions);
        }
    }

    /// <summary>"Skip" while releases are offered, else "OK".</summary>
    public string CloseText
    {
        get => closeText;
        private set => SetField(ref closeText, value);
    }

    /// <summary>How long after the last check a closing window or dialog starts a new one.</summary>
    public TimeSpan StaleAfter { get; set; } = TimeSpan.FromMinutes(30);

    private DateTime lastCheck = DateTime.UtcNow;

    /// <summary>
    /// Called when a window or dialog inside the app closes. When the app has been open longer than <see cref="StaleAfter"/>
    /// since its last check, it checks again, quietly like the check at start; never while a popup or download is open,
    /// and never when checking is off in the settings.
    /// </summary>
    public Task CheckIfStaleAsync()
    {
        if (IsOffered || IsBusy || !settings.CheckForUpdatesAtStart || DateTime.UtcNow - lastCheck < StaleAfter)
        {
            return Task.CompletedTask;
        }
        return CheckAsync();
    }

    /// <summary>The last check started from the menu.</summary>
    public Task Checking { get; private set; } = Task.CompletedTask;

    /// <summary>The user chose Help > Check for updates.</summary>
    public event Action? Asked;

    /// <summary>Help > Check for updates.</summary>
    public RelayCommand CheckNow => new(() =>
    {
        Asked?.Invoke();
        Checking = CheckAsync(fromMenu: true);
    });

    /// <summary>How long after the last check a Refresh asks again: GitHub limits the requests from one network.</summary>
    public TimeSpan RefreshAfter { get; set; } = TimeSpan.FromMinutes(15);

    /// <summary>With Refresh (owner 2026-12-27): quiet unless something is newer, and off with the setting.</summary>
    public Task CheckOnRefreshAsync() => IsOffered || !settings.CheckForUpdatesAtStart || DateTime.UtcNow - lastCheck < RefreshAfter
        ? Task.CompletedTask
        : CheckAsync();

    // One release to pick, installed by this app: the popup's message names it, so its button only says what it does.
    private bool IsSingleChoice => !opensReleasePage && found != null && found.Betas.Count + (found.Stable == null ? 0 : 1) == 1;

    private string Label(Release release, string format) =>
        IsSingleChoice ? Strings.UpdateRestart : string.Format(CultureInfo.CurrentCulture, format, release.Version);

    // What a button reads before its download: "Update" alone for a single choice, whose size is that of "Update and restart".
    private string Offered(string label) => IsSingleChoice ? Strings.UpdateNow : label;

    /// <summary>What sizes the stable button; it never changes, so the popup keeps its size (#1202).</summary>
    public string? StableLabel => found?.Stable is { } stable ? Label(stable, Strings.UpdateToStable) : null;

    /// <summary>The stable choice's text, or null when no newer stable release exists.</summary>
    public string? StableText => IsReady && readyRelease == found?.Stable ? Strings.UpdateRestart
        : StableLabel is { } label ? Offered(label) : null;

    /// <summary>Once a download is ready, only its own button works.</summary>
    public bool CanPickStable => !IsBusy && (!IsReady || readyRelease == found?.Stable);

    /// <summary>One choice per newer beta line, newest line first (#511); empty when no newer beta exists.</summary>
    public IReadOnlyList<UpdateChoice> BetaChoices => found?.Betas
        .Select(beta =>
        {
            var label = Label(beta, Strings.UpdateToBeta);
            return IsReady && beta == readyRelease
                ? new UpdateChoice(Strings.UpdateRestart, label, true, RestartNow)
                : new UpdateChoice(Offered(label), label, !IsReady, new(() => _ = InstallAsync(beta)));
        })
        .ToList() ?? [];

    /// <summary>The hint that a choice opens the release page (portable, Linux, macOS that cannot replace itself); null when it installs or with nothing to choose.</summary>
    public string? Note => !opensReleasePage || (found?.Stable == null && found?.Betas.Count is null or 0) ? null
        : kind switch { UpdateKind.MacOs => Strings.UpdateMacOsNote, UpdateKind.Linux => Strings.UpdateLinuxNote, _ => Strings.UpdatePortableNote };

    /// <summary>True after a failed install: the popup links the offered release's page, to install it by hand (#1402).</summary>
    public bool OffersInstaller => lastFailure != null && !opensReleasePage && (found?.Stable ?? found?.Betas.FirstOrDefault()) != null;

    public RelayCommand OpenInstallerPage => new(() =>
    {
        if ((found?.Stable ?? found?.Betas.FirstOrDefault()) is { } release)
        {
            openPage(release.Page);
            log.Add($"Opened the release page of {release.Version}");
        }
    });

    /// <summary>The download's progress, or why the update failed.</summary>
    public string? Status
    {
        get => status;
        private set => SetField(ref status, value);
    }

    public RelayCommand UpdateToStable => new(() =>
    {
        if (IsReady)
        {
            RestartNow.Execute(null);
        }
        else
        {
            _ = InstallAsync(stable: true);
        }
    });

    public RelayCommand Skip => new(() =>
    {
        IsOffered = false;
        if (found?.Stable != null || found?.Betas.Count > 0)
        {
            log.Add("Update skipped");
        }
    });

    /// <summary>The check after the window opens, unless it is turned off in the settings (#126).</summary>
    public Task CheckAtStartAsync()
    {
        if (!settings.CheckForUpdatesAtStart)
        {
            log.Add("Update check at start is off in the settings");
            return Task.CompletedTask;
        }
        return CheckAsync();
    }

    /// <summary>
    /// Asks GitHub for newer releases; opens the popup if there are any, or, from the menu, also when there are none or
    /// the check failed. Never throws.
    /// </summary>
    public async Task CheckAsync(bool fromMenu = false)
    {
        if (IsBusy)
        {
            return; // a download runs; its popup stays
        }
        lastCheck = DateTime.UtcNow;
        Step?.Invoke(Strings.AlivenessUpdateSearching);
        UpdateCheckResult result;
        try
        {
            result = await UpdateCheck.FindAsync(http, current, timeout, kind, saved, useSaved: !fromMenu);
        }
        catch (Exception e)
        {
            // The check handles every expected failure; anything else must not reach the window either.
            result = new UpdateCheckResult(null, [], $"Update check skipped: {e.Message}", e.Message);
        }
        log.Add(result.Log);
        if (!settings.BetasOffered && result.Betas.Count > 0)
        {
            result = result with { Betas = [] };
            log.Add(settings.BetasUnlocked ? "Betas are off in the settings: the beta is not offered" : "Beta updates need an unlock code: the beta is not offered");
        }
        var newer = result.Stable != null || result.Betas.Count > 0;
        // The strip always says how the check ended, also at start and when nothing is shown.
        Step?.Invoke(newer ? Strings.AlivenessUpdateFound : result.SkippedBecause != null ? Strings.AlivenessUpdateFailed : Strings.AlivenessUpdateNone);
        if (!newer && !fromMenu)
        {
            return; // nothing to show; a popup the menu's check opened meanwhile stays
        }
        found = result;
        OnPropertyChanged(nameof(StableLabel));
        OnPropertyChanged(nameof(StableText));
        OnPropertyChanged(nameof(CanPickStable));
        OnPropertyChanged(nameof(BetaChoices));
        OnPropertyChanged(nameof(Note));
        OnPropertyChanged(nameof(NewVersions));
        OnPropertyChanged(nameof(OffersInstaller));
        Status = newer && lastFailure != null ? string.Format(CultureInfo.CurrentCulture, Strings.UpdateFailed, lastFailure) : null;
        CloseText = newer ? Strings.UpdateSkip : Strings.UpdateClose;
        Message = newer ? ""
            : result.SkippedBecause is { } reason ? string.Format(CultureInfo.CurrentCulture, Strings.UpdateCheckFailed, reason)
            // A beta that is not unlocked may well have newer betas: "up to date" would be wrong.
            : string.Format(CultureInfo.CurrentCulture, current.Contains("-beta.", StringComparison.Ordinal) && !settings.BetasUnlocked
                ? Strings.UpdateBetaLocked : Strings.UpdateUpToDate, current);
        IsOffered = newer || fromMenu;
    }

    /// <summary>
    /// The picked release. Portable (or macOS that cannot replace itself): opens its page and closes the popup. Msi and macOS: downloads, verifies and installs it; a failure
    /// is shown in <see cref="Status"/> and this app keeps running.
    /// </summary>
    /// <param name="stable">The stable release, or else the newest beta.</param>
    public Task InstallAsync(bool stable) => InstallAsync(stable ? found?.Stable : found?.Betas.FirstOrDefault());

    private async Task InstallAsync(Release? release)
    {
        if (IsBusy || release == null)
        {
            return;
        }
        if (opensReleasePage)
        {
            openPage(release.Page);
            log.Add($"Opened the release page of {release.Version}");
            IsOffered = false;
            return;
        }
        IsBusy = true;
        try
        {
            using var cancel = new CancellationTokenSource(DownloadTimeout);
            downloading = cancel;
            cancelled = false;
            var progress = new Progress<int>(percent =>
            {
                if (IsBusy)
                {
                    Status = string.Format(CultureInfo.CurrentCulture, Strings.UpdateDownloading, release.Version, percent);
                }
            });
            // Windows Installer may need the installed version's .msi to remove it during this upgrade or a later
            // uninstall (#222), so that one stays. Older ones (about 80 MB each) are no longer installed and go.
            Directory.CreateDirectory(folder);
            var file = Path.Combine(folder, release.Download.Segments[^1]);
            var installed = Path.Combine(folder, MsiName(current));
            foreach (var old in Directory.GetFiles(folder, "*.msi"))
            {
                if (!string.Equals(old, installed, StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        File.Delete(old);
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                    {
                        // Only space: a leftover never blocks the update. The next update tries again.
                        log.Add($"Could not delete {old}: {e.Message}");
                    }
                }
            }
            await VerifiedDownload.DownloadAsync(http, release, file, ((IProgress<int>)progress).Report, cancel.Token);
            log.Add($"Downloaded {release.Version} to {file}; waiting for the restart");
            Step?.Invoke(Strings.AlivenessUpdateDownloaded);
            IsBusy = false;
            SetReady(file, release);
            Status = string.Format(CultureInfo.CurrentCulture, Strings.UpdateReady, release.Version);
        }
        catch (OperationCanceledException) when (cancelled)
        {
            log.Add($"Update to {release.Version} cancelled");
            IsBusy = false;
            Status = Strings.UpdateCancelled;
        }
        catch (Exception e) when (e is HttpRequestException or IOException or UnauthorizedAccessException or OperationCanceledException
            or InvalidDataException or System.ComponentModel.Win32Exception)
        {
            log.Add($"Update to {release.Version} failed: {e.Message}");
            IsBusy = false;
            Status = string.Format(CultureInfo.CurrentCulture, Strings.UpdateFailed, e.Message);
        }
        finally
        {
            downloading = null;
        }
    }

    /// <summary>The .msi file name of a version, as the release assets name it.</summary>
    private static string MsiName(string version) => $"usb-helper-{version}-windows-x64.msi";
}

/// <summary>A button of the update popup: its text, and the command that takes that release (#511).</summary>
/// <param name="Label">What sizes the button, whatever <paramref name="Text"/> it shows.</param>
public sealed record UpdateChoice(string Text, string Label, bool IsEnabled, RelayCommand Choose);
