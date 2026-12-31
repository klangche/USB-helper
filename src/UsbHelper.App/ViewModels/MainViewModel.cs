using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using UsbHelper.App.AvTest;
using UsbHelper.App.Licensing;
using UsbHelper.App.Report;
using UsbHelper.App.Resources;
using UsbHelper.App.Settings;
using UsbHelper.App.Update;
using UsbHelper.Core.Database;
using UsbHelper.Core.Detection;
using UsbHelper.Core.Diagnostics;
using UsbHelper.Core.Export;
using UsbHelper.Core.Topology;

namespace UsbHelper.App.ViewModels;

/// <summary>
/// A platform or computer profile in one of the checkbox lists. Unchecked at start, except the default systems and the
/// detected one.
/// </summary>
public sealed class ProfileOption(string label, ResolvedProfile profile, SimulatedLaptop? laptop = null) : ObservableObject
{
    /// <summary>The simulated laptop this line stands for (#774), or null for a system or a database computer.</summary>
    public SimulatedLaptop? Laptop { get; } = laptop;

    /// <summary>The hover: where a simulated laptop's hub count comes from; null for the others.</summary>
    public string? Tip => Laptop?.Source;

    private bool isChecked;

    public string Label { get; } = label;

    /// <summary>The name in the Computers menu: without the bracket ("ASUS ExpertBook B5402"); <see cref="MenuTip"/> has the rest.</summary>
    public string MenuLabel => Laptop != null && Label.IndexOf(" (", StringComparison.Ordinal) is > 0 and var cut ? Label[..cut] : ShortLabel;

    /// <summary>The hover in the Computers menu: the full name, then where its numbers come from.</summary>
    public string MenuTip => Tip is { Length: > 0 } source ? $"{Label}{Environment.NewLine}{source}" : Label;

    /// <summary>
    /// The name in the window: "macOS M-series" for an operating system, brand and model, "ASUSTeK ROG Strix G713RW", for
    /// a computer; <see cref="Label"/> when another option has the same short name, as two Macs can. Exports and the log
    /// keep <see cref="Label"/>.
    /// </summary>
    public string ShortLabel { get; private set; } = laptop?.Name ?? ShortName(profile) ?? label;

    private static string? ShortName(ResolvedProfile profile) => profile.Find("manufacturer")?.Scalar is string manufacturer
            ? MainViewModel.BrandAndModel(manufacturer, profile.Find("name")?.Scalar as string ?? profile.Find("model")?.Scalar as string)
        : profile.PlatformName is { Length: > 0 } platform && profile.ChipName is { Length: > 0 } chip ? $"{platform} {chip}"
        : null;

    /// <summary>Gives every option whose short name is not unique its full <see cref="Label"/>: the result lines tell systems apart by name.</summary>
    public static void KeepShortLabelsUnique(IEnumerable<ProfileOption> options)
    {
        foreach (var same in options.GroupBy(option => option.ShortLabel, StringComparer.CurrentCultureIgnoreCase).Where(group => group.Count() > 1))
        {
            foreach (var option in same)
            {
                option.ShortLabel = option.Label;
            }
        }
    }

    public ResolvedProfile Profile { get; } = profile;

    public bool IsChecked
    {
        get => isChecked;
        set => SetField(ref isChecked, value);
    }

    /// <summary>The chip's cross in the Computers menu: unticks this line.</summary>
    public RelayCommand Untick => field ??= new RelayCommand(() => IsChecked = false);

    /// <summary>The chip's name in the profile menu, for example <c>M-series</c>; the computer's label for a computer.</summary>
    public string ChipLabel => Profile.ChipName is { Length: > 0 } chip ? chip : Label;
    /// <summary>
    /// False when the selected guide does not cover this operating system or chip (#418): grey in the results and not
    /// judged by the guide (#468), and named in a note (#453); it stays clickable and its tick is kept.
    /// </summary>
    public bool IsCovered { get; set; } = true;
}

/// <summary>One operating system in the profile menu (#286), with a tick per chip.</summary>
public sealed class PlatformGroup : ObservableObject
{
    private readonly Action<Action>? batch;

    public PlatformGroup(string name, IReadOnlyList<ProfileOption> chips, Action<Action>? batch = null)
    {
        Name = name;
        Chips = chips;
        this.batch = batch;
    }

    public string Name { get; }

    public IReadOnlyList<ProfileOption> Chips { get; }

    /// <summary>Clicking the name (#295): ticks every chip, or unticks them all when every one is ticked already.</summary>
    public RelayCommand ToggleAll => field ??= new RelayCommand(() =>
    {
        var tick = !Chips.All(chip => chip.IsChecked);
        // One check of the setup for all chips, not one per chip (owner: "faster to click all three separately").
        (batch ?? (change => change()))(() =>
        {
            foreach (var chip in Chips)
            {
                chip.IsChecked = tick;
            }
        });
    });
}

/// <summary>
/// A guide in the profile menu (#286): one at a time. A guide with <c>selectable: false</c> is not listed (pending verification).
/// Custom (#300) is the last one: its guide is null until a valid custom.yaml is saved, and it has Wizard... and Edit raw file... links.
/// </summary>
public sealed class GuideOption(Guide? guide, RelayCommand? edit = null, RelayCommand? editFile = null) : ObservableObject
{
    private bool isSelected;
    private Guide? guide = guide;

    /// <summary>The guide; null for Custom without a valid custom.yaml.</summary>
    public Guide? Guide
    {
        get => guide;
        set
        {
            if (SetField(ref guide, value))
            {
                info = null;
                OnPropertyChanged(nameof(IsProAv));
                OnPropertyChanged(nameof(Info));
                OnPropertyChanged(nameof(HasInfo));
                OnPropertyChanged(nameof(Detail));
            }
        }
    }

    /// <summary>Custom (#300): the user's own guide, edited in its own window.</summary>
    public bool IsCustom => EditCommand != null;

    /// <summary>"Wizard...": opens the philosophy wizard on Custom (#402, #432); null for every other guide.</summary>
    public RelayCommand? EditCommand { get; } = edit;

    /// <summary>"Edit raw file...": opens Custom's text editor (#300); null for every guide but Custom.</summary>
    public RelayCommand? EditFileCommand { get; } = editFile;

    public string Label => IsCustom ? Strings.CustomGuide : Guide!.Name;

    public bool IsEnabled => IsCustom || (Guide!.Selectable && !Guide.NeedsNewerApp);

    /// <summary>The platform profiles, for the names in <see cref="Detail"/>.</summary>
    public IReadOnlyDictionary<string, ResolvedProfile>? Platforms { get; init; }

    /// <summary>
    /// The hover of the philosophy's ⓘ button (#327, #390, #397): its menu line, sign-off and source; null for a v3 guide
    /// and Custom, which have no ⓘ.
    /// </summary>
    public string? Detail => Info?.Summary;

    /// <summary>The philosophy's details behind its ⓘ button (#397); null for a v3 guide and for Custom.</summary>
    public GuideInfo? Info => info ??= IsCustom ? null : GuideInfo.Of(Guide, Platforms);

    public bool HasInfo => Info != null;

    private GuideInfo? info;

    /// <summary>A ProAV guide (<c>proav: 1</c>), marked in the menu (#299).</summary>
    public bool IsProAv => Guide?.ProAv == true;

    public bool IsSelected
    {
        get => isSelected;
        set => SetField(ref isSelected, value);
    }
}

/// <summary>One checked profile in the status field.</summary>
/// <param name="Word">Its result: stable, potentially unstable, unstable or unknown.</param>
/// <param name="Details">Its exceeded hub, tier and display checks; none when nothing is exceeded.</param>
public sealed record StatusRow(string Label, string Word, string Color, IReadOnlyList<string> Details);

/// <summary>One line of the side panel's counts table (#265): a bus, or all buses together when none is reported.</summary>
/// <param name="Bus">"USB 2", "USB 3", or the name of the combined line.</param>
/// <param name="Hubs">The hubs on the bus, the user's cable marks counted; "at least N" when the number is a minimum, as is the next.</param>
/// <param name="DeepestTier">The deepest tier on the bus, the user's cable marks counted.</param>
public sealed record BusCountsRow(string Bus, string Hubs, string DeepestTier);

/// <param name="Header">
/// Profile (the strictest, when several are checked; never for a detected fact), kind (detected, database, risk, unknown)
/// and subject.
/// </param>
public sealed record FindingItem(string Header, string Message)
{
    /// <summary>Already said as the reason under a system in the panel, so not said again below (the report and the log keep it).</summary>
    public bool UnderRow { get; init; }

    /// <summary>What the finding is about, to select it in the tree.</summary>
    public string SubjectId { get; init; } = "";

    /// <summary>Reported by the operating system (an error, a disconnection), not judged by a limit.</summary>
    public bool Detected { get; init; }

    public string SubjectName { get; init; } = "";
}

/// <summary>
/// One entry in the panel's problems group (#1477): one device or thing with its reasons, or several that share a cause,
/// each still named on its own line.
/// </summary>
/// <param name="Rank">The worst first: 0 missing, 1 a fault or over a maximum, 2 over a recommendation or no MST, 3 reconnected.</param>
public sealed record Problem(string Title, string Color, int Rank, IReadOnlyList<OutcomeIssue> Lines)
{
    public bool HasTitle => Title.Length > 0;
}

/// <summary>
/// One issue of an outcome group (#369), said once; clicking it selects <see cref="SubjectId"/> in the tree and opens
/// what was counted (#397).
/// </summary>
/// <param name="Counted">What was counted, part by part with its origin (#326); null when the finding counts nothing.</param>
public sealed class OutcomeIssue(string text, string subjectId, string? counted = null) : ObservableObject
{
    private bool isOpen;

    public string Text { get; } = text;

    /// <summary>The line in the panel: what it is about, then why. The philosophy is named above, so not on every line.</summary>
    public string Shown { get; init; } = text;

    /// <summary>What it is about, the heading in the problems group.</summary>
    public string Subject { get; init; } = "";

    /// <summary>Clears a gone or reconnected device; null for the others.</summary>
    public RelayCommand? Clear { get; init; }

    public bool CanClear => Clear != null;

    /// <summary>The reason without its subject.</summary>
    public string Why { get; init; } = text;

    public string SubjectId { get; } = subjectId;

    public string? Counted { get; } = counted;

    /// <summary>The count lines show only once the issue is opened (#397).</summary>
    public bool IsOpen
    {
        get => isOpen;
        set
        {
            if (SetField(ref isOpen, value))
            {
                OnPropertyChanged(nameof(ShowsCounted));
            }
        }
    }

    public bool ShowsCounted => IsOpen && Counted != null;

    /// <summary>Which issue this is, to open it again when the results are built again (#406).</summary>
    public string Key => $"{SubjectId}|{Text}";
}

/// <summary>
/// One row of the status panel (#1475): a system or a computer, its result when something is wrong and the reasons under it.
/// Systems of one operating system with the same result share a row.
/// </summary>
/// <param name="Name">"macOS", or the computer's name.</param>
/// <param name="Detail">The chips the row covers, "M-series, Intel", or what is known about the computer; may be empty.</param>
/// <param name="Word">"Over limit", "Fault", "No MST" or "Not fully known"; empty when within limits.</param>
/// <param name="Systems">The short names of the systems the row covers.</param>
/// <param name="Hint">For a row that is not fully known: why, one line per system; null for the others.</param>
public sealed class OutcomeRow(string name, string detail, string word, string color, IReadOnlyList<string> systems,
    IReadOnlyList<OutcomeIssue> issues, string? hint = null) : ObservableObject
{
    private bool isExpanded;

    public string Name { get; } = name;

    public string Detail { get; } = detail;

    public string Word { get; } = word;

    public string Color { get; } = color;

    public IReadOnlyList<string> Systems { get; } = systems;

    public IReadOnlyList<OutcomeIssue> Issues { get; } = issues;

    public string? Hint { get; } = hint;

    /// <summary>Not fully known (#397): quiet, never listing findings; a click shows why.</summary>
    public bool IsQuiet => Hint != null;

    public double TitleOpacity => IsQuiet ? 0.7 : 1;

    /// <summary>A filled dot in the result's colour; a hollow one when not fully known (#397).</summary>
    public string Mark => IsQuiet ? "○" : "●";

    /// <summary>Which row this is, to open it again when the results are built again (#406).</summary>
    public string Key => $"{Name}|{Detail}|{Word}";

    public bool IsExpanded
    {
        get => isExpanded;
        set
        {
            if (SetField(ref isExpanded, value))
            {
                OnPropertyChanged(nameof(ShowsHint));
            }
        }
    }

    public bool ShowsHint => IsExpanded && IsQuiet;

    public RelayCommand Toggle => toggle ??= new RelayCommand(() => IsExpanded = !IsExpanded);

    private RelayCommand? toggle;
}

/// <summary>A group of the status panel (#1475): "This computer", "Systems" or "Simulated computers"; shown only with rows.</summary>
public sealed class ResultSection(string title) : ObservableObject
{
    public string Title { get; } = title;

    public ObservableCollection<OutcomeRow> Rows { get; } = [];

    public bool HasRows => Rows.Count > 0;

    internal void Fill(IEnumerable<OutcomeRow> rows)
    {
        Rows.Clear();
        foreach (var row in rows)
        {
            Rows.Add(row);
        }
        OnPropertyChanged(nameof(HasRows));
    }
}

/// <summary>The session popup (#341): a new session after a break, or a restart into a newer installed version.</summary>
/// <param name="Text">What the popup asks.</param>
/// <param name="Restart">True for the restart question ("Restart" or "Later"), false for "New session" or "Keep this session".</param>
public sealed record SessionOffer(SessionBreak Break, string Text, bool Restart);

public sealed record DisconnectedItem(string Text, RelayCommand Clear)
{
    public string SubjectId { get; init; } = "";

    /// <summary>Still gone, not one that came back.</summary>
    public bool Missing { get; init; }
}

/// <summary>
/// The main window's state. Uses only Core types, so it is the same on every operating system.
/// The window shows before anything is read (#86): call <see cref="LoadDatabase"/>, <see cref="ReadingDisplays"/> and
/// <see cref="Load(IReadOnlyList{UsbNode}, IReadOnlyList{DisplayMonitor})"/> once each, in that order, then
/// <see cref="Apply"/> for every batch of USB changes and <see cref="DisplaysChanged"/> for every display change, on the
/// UI thread.
/// </summary>
public sealed class MainViewModel : ObservableObject
{
    private SessionHistory history = new();

    // The setup on each of the computer's ports this session (#342).
    private PortTesting ports = new();
    private IReadOnlyList<Finding> portFindings = [];
    private readonly EventLog log;

    /// <summary>The strip at the bottom of the window (#473).</summary>
    public AlivenessViewModel Aliveness { get; } = new();

    /// <summary>The Tests window (#587, #715): Speed and Reconnects between Start and Stop, with a live log.</summary>
    public TestsViewModel Tests => field ??= new TestsViewModel(() => new TestsSnapshot(tree, otherHalves)) { Did = UserDid, RoomName = () => RoomName, WarningsChanged = ApplyTestWarnings };

    /// <summary>
    /// A user action (#714): one log line, and the same text as a label on the aliveness strip, so the two never disagree.
    /// On the UI thread.
    /// </summary>
    public void UserDid(string text)
    {
        log.Add(text);
        Aliveness.Switched(text, restarts: false);
    }

    /// <summary>The user opened a window (#714): "Opened Settings".</summary>
    public void Opened(string window) => UserDid(string.Format(CultureInfo.CurrentCulture, Strings.DidOpen, window));

    /// <summary>The user closed a window (#714): "Closed Settings".</summary>
    public void Closed(string window) => UserDid(string.Format(CultureInfo.CurrentCulture, Strings.DidClose, window));

    // The USB 2 halves of hubs shown as one, from the last tree shown, for the hub sums of the Speed test.
    private IReadOnlyDictionary<string, HubHalf> otherHalves = new Dictionary<string, HubHalf>();
    private Func<IReadOnlyList<DisplayMonitor>?> readMonitors;
    private ComputerIdentity identity;
    // The user's marks for active cables and extenders per port id: each adds its hubs and tiers (#307). They last
    // while the app runs.
    private readonly Dictionary<string, CableMark> marks = [];
    private IReadOnlyList<UsbNode> tree = [];
    private Guide? guide;
    private HardwareDatabase? database;
    // Custom (#300), the last guide in the menu; null while locked.
    private GuideOption? customOption;
    private NodeViewModel? selectedNode;
    private string? notice;
    private bool isLoading = true;
    private string loadingStage = Strings.LoadingDatabase;
    private string? selectedControllerId;
    // The host is selected: no controller's ports are opened for it.
    private bool allControllers;
    // Owner decision in #208: until the user selects an item or opens or closes a controller, the selection and the open
    // controller follow what is plugged in. Refresh follows again.
    private bool following = true;
    // Set while the app itself opens and closes controllers, so that is not taken for the user's choice.
    private bool laying;
    // Connected hubs and devices per controller id at the last refresh, to see which controller grew.
    private Dictionary<string, int> controllerSizes = [];
    // The controller items whose open or closed state is watched for the user's choice.
    private readonly HashSet<NodeViewModel> watched = [];
    // The last refresh's monitors and its result for all controllers, for the setup export.
    private IReadOnlyList<DisplayMonitor>? monitors;
    private SystemsReport lastReport = DiagnosticEvaluator.EvaluateAll([], [], []);

    /// <summary>A model whose database is already loaded (or failed to load): it waits for the USB tree.</summary>
    public MainViewModel(
        HardwareDatabase? database, IReadOnlyList<DatabaseError> databaseErrors, ComputerIdentity identity,
        Func<IReadOnlyList<DisplayMonitor>?>? readMonitors = null, EventLog? log = null, SettingsViewModel? settings = null,
        CodeEntitlements? entitlements = null)
        : this(identity, readMonitors, log, settings, entitlements)
    {
        LoadDatabase(database, databaseErrors);
    }

    /// <summary>A model for the window before anything is read: it shows "Loading database..." first.</summary>
    /// <param name="readMonitors">Reads the active monitors, or null when unknown. Called on every refresh.</param>
    /// <param name="log">The session's event log; a new one when null.</param>
    /// <param name="settings">The settings (#126); the defaults, kept in memory only, when null.</param>
    /// <param name="entitlements">The unlock code (#234); from this build's keys and <paramref name="settings"/> when null.</param>
    public MainViewModel(
        ComputerIdentity identity, Func<IReadOnlyList<DisplayMonitor>?>? readMonitors = null, EventLog? log = null, SettingsViewModel? settings = null,
        CodeEntitlements? entitlements = null)
    {
        Disconnected.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasDisconnected));
        ClearAllDisconnected = new RelayCommand(() =>
        {
            // A copy: each Clear rebuilds the list.
            foreach (var item in Disconnected.ToList())
            {
                item.Clear.Execute(null);
            }
        });
        Findings.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasFindings));
            OnPropertyChanged(nameof(SetupFindings));
        };
        Settings = settings ?? new SettingsViewModel();
        Settings.Did = UserDid;
        Settings.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SettingsViewModel.RememberCheckedProfiles))
            {
                KeepCheckedProfiles(); // Turned on: keep what is checked now.
            }
            if (e.PropertyName is nameof(SettingsViewModel.Branding) or nameof(SettingsViewModel.CompanyName) or nameof(SettingsViewModel.LogoPreview))
            {
                OnPropertyChanged(nameof(ShowsBranding));
                OnPropertyChanged(nameof(BrandingName));
                OnPropertyChanged(nameof(BrandingLogo)); // Also when a new logo replaced the old one under the same path.
            }
            if (e.PropertyName == nameof(SettingsViewModel.ActiveTheme))
            {
                OnPropertyChanged(nameof(UsesDesign));
            }
            if (e.PropertyName == nameof(SettingsViewModel.CompanyName))
            {
                LogCompanyAndLicence();
            }
        };
        this.log = log ?? new EventLog();
        this.log.Added += Aliveness.Logged;
        entitlements ??= new CodeEntitlements(LicenceKeys.All, Settings, this.log, BuildInfo.FreeUnlock);
        Entitlements = entitlements;
        Settings.Gate(entitlements);
        entitlements.Changed += (_, _) =>
        {
            LogCompanyAndLicence();
            OnPropertyChanged(nameof(PdfTip));
            CustomAccessChanged();
        };
        LogCompanyAndLicence();
        Unlock = new UnlockViewModel(entitlements) { Did = UserDid };
        Log = new LogViewModel(this.log) { Did = UserDid, Clean = LogForFile };
        this.readMonitors = readMonitors ?? (() => null);
        this.identity = identity;
        SetIdentity(identity);
        ExportProfileCommand = new RelayCommand(ReportMachine, () => CanExport);
        SubmitBugCommand = new RelayCommand(() => Window?.ShowReport(ReportKind.Bug));
        ExportLogCommand = new RelayCommand(() => Window?.ExportLog());
        ExitCommand = new RelayCommand(() => Window?.Exit());
        AboutCommand = new RelayCommand(() => Window?.ShowAbout());
        SettingsCommand = new RelayCommand(() => Window?.ShowSettings());
        UnlockCommand = new RelayCommand(() => Window?.ShowUnlock());
        CopyTreeCommand = new RelayCommand(() =>
        {
            UserDid(Strings.DidCopyTree);
            Window?.CopyText(TreeWithHeader());
        }, () => Roots.Count > 0);
        // Export is Pro: while locked the command opens the Get Pro popup.
        ExportSetupCommand = new RelayCommand(() =>
        {
            if (Entitlements.IsUnlocked(Feature.Pro))
            {
                Window?.ExportSetup();
            }
            else
            {
                Window?.ShowPro();
            }
        }, () => Roots.Count > 0);
        ShowLogCommand = new RelayCommand(() => Window?.ShowLog());
        ShowTestsCommand = new RelayCommand(() => Window?.ShowTests());
        RefreshCommand = new RelayCommand(() => Window?.ConfirmRefresh(), () => !IsLoading && !IsViewing);
        RefreshOrCloseCommand = new RelayCommand(() =>
        {
            if (IsViewing)
            {
                Window?.CloseFile();
            }
            else
            {
                Window?.ConfirmRefresh();
            }
        }, () => IsViewing || !IsLoading);
        OpenFileCommand = new RelayCommand(() => Window?.OpenFile());
        CloseFileCommand = new RelayCommand(() => Window?.CloseFile(), () => IsViewing);
    }

    /// <summary>File > Refresh and the toolbar's Refresh button (#206): the window asks what to clear.</summary>
    public RelayCommand RefreshCommand { get; }

    /// <summary>The user refreshed (F5, the menu): the moment to look for updates too.</summary>
    public event Action? UserRefreshed;

    /// <summary>
    /// Raised by <see cref="RequestRefresh"/>: whoever reads the USB tree reads it again and calls
    /// <see cref="Load(IReadOnlyList{UsbNode}, IReadOnlyList{DisplayMonitor})"/>.
    /// </summary>
    public event Action? RefreshRequested;

    /// <summary>
    /// Reads the USB tree and the displays again (#206). With <paramref name="clearLog"/> it is a fresh start: the log is
    /// emptied and the disconnected and reconnected devices are forgotten. Cable marks and checked profiles stay.
    /// Does nothing when nobody reads the tree (an operating system without detection), or while a read is running, so
    /// two reads never overlap.
    /// </summary>
    /// <param name="logged">False to leave out the "Refresh" log line (a new session's line stands for it, #341).</param>
    public void RequestRefresh(bool clearLog, bool logged = true)
    {
        if (RefreshRequested is null || IsLoading)
        {
            return;
        }
        if (clearLog)
        {
            ClearSession();
            log.Add("Refresh: log and disconnected devices cleared");
            Aliveness.Switched(Strings.AlivenessRefreshCleared);
        }
        else if (logged)
        {
            log.Add("Refresh");
            Aliveness.Switched(Strings.AlivenessRefresh); // drawn on the strip like the other marks (#653)
        }
        // #208: the fresh read picks the busiest controller again, as at start, and follows from there.
        following = true;
        allControllers = false;
        selectedControllerId = null;
        controllerSizes = [];
        SelectedNode = null;
        LoadingStage = Strings.ReadingDevices;
        usedDisplayReads = displayReads;
        IsLoading = true;
        RefreshRequested();
        if (clearLog || logged)
        {
            UserRefreshed?.Invoke(); // after the read has started; nothing waits for the network
        }
    }

    // What a fresh session forgets (#206, #341): the log, the disconnected and reconnected devices and the ports
    // tested (#342).
    private void ClearSession()
    {
        log.Clear();
        history.Reset();
        ports.Reset();
        portFindings = [];
        PortStatus = null;
    }

    /// <summary>Notices sleep and long sessions (#341); tests give it their own clock.</summary>
    public SessionWatch Session { get; init; } = new();

    /// <summary>The version installed on disk now (#341), or null when it cannot be read; tests replace it.</summary>
    internal Func<string?> InstalledVersion { get; init; } = InstalledApp.Version;

    /// <summary>The running version; tests replace it.</summary>
    internal string RunningVersion { get; init; } = AppVersion.Current;

    /// <summary>Starts the installed version and closes this one (#341); set by the app.</summary>
    public Action? RestartRequested { get; set; }

    /// <summary>The popup asking for a new session or a restart (#341), or null when none is open.</summary>
    public SessionOffer? SessionOffer
    {
        get => sessionOffer;
        private set => SetField(ref sessionOffer, value);
    }

    private SessionOffer? sessionOffer;

    /// <summary>Call every <see cref="SessionWatch.Tick"/>.</summary>
    public void SessionTick() => Offer(Session.Ticked());

    /// <summary>Call when the main window is activated.</summary>
    public void SessionActivated() => Offer(Session.Activated());

    // A break: a newer installed version asks for a restart instead of a new session.
    private void Offer(SessionBreak? found)
    {
        if (found == null)
        {
            return;
        }
        var installed = InstalledVersion();
        var newer = installed != null && ReleaseVersion.Parse(installed) is { } onDisk && ReleaseVersion.Parse(RunningVersion) is { } running
            && onDisk.CompareTo(running) > 0;
        SessionOffer = newer
            ? new SessionOffer(found, string.Format(CultureInfo.CurrentCulture, Strings.SessionNewerInstalled, installed, RunningVersion), Restart: true)
            : new SessionOffer(found, found.Kind == SessionBreakKind.Sleep
                ? Strings.SessionSlept
                : string.Format(CultureInfo.CurrentCulture, Strings.SessionOpenSince, found.Started.ToString("dddd d MMMM", CultureInfo.CurrentCulture)), Restart: false);
        log.Add(newer ? $"USB-helper {installed} is installed; this window is {RunningVersion}" : found.Kind == SessionBreakKind.Sleep
            ? $"The computer slept ({found.Duration})"
            : $"Open since {found.Started.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)}");
    }

    /// <summary>
    /// "New session" (#341): clears the log, the disconnected and reconnected devices and the findings, starts the log
    /// with the session line and reads the tree again. Cable marks and settings stay.
    /// </summary>
    public void StartNewSession()
    {
        SessionOffer = null;
        Session.NewSession();
        ClearSession();
        log.SessionStarted(RunningVersion, newSession: true);
        Refresh(); // The findings and the disconnected list follow the cleared history at once.
        // A read already running brings the fresh tree; otherwise read it again, as Refresh does, without its log line.
        if (!IsLoading)
        {
            RequestRefresh(clearLog: false, logged: false);
        }
    }

    /// <summary>"Keep this session" or "Later" (#341): nothing is cleared; the log says it was kept.</summary>
    public void KeepSession()
    {
        if (SessionOffer is not { } offer)
        {
            return;
        }
        SessionOffer = null;
        Session.Keep();
        log.Add(offer.Restart ? "Restart later" : offer.Break.KeptText);
    }

    /// <summary>"Restart" (#341): starts the installed version and closes this one.</summary>
    public void Restart()
    {
        SessionOffer = null;
        Session.Keep(); // If the restart fails, this window goes on and is asked again at the next break.
        log.Add("Restarting into the installed version");
        RestartRequested?.Invoke();
    }

    /// <summary>The database load result: the profiles fill in and the window moves on to "Reading USB devices...".</summary>
    /// <param name="version">The database branch commit it comes from (#290), for the log and the About window; null when unknown.</param>
    public void LoadDatabase(HardwareDatabase? loaded, IReadOnlyList<DatabaseError> errors, DatabaseVersion? version = null)
    {
        if (loaded != null)
        {
            log.DatabaseLoaded(loaded);
        }
        else if (errors.Count > 0)
        {
            log.DatabaseFailed(errors);
        }
        UseVersion(version);
        DatabaseErrors = errors.Select(error => error.ToString()).ToList();
        OnPropertyChanged(nameof(DatabaseErrors));
        OnPropertyChanged(nameof(HasDatabaseErrors));
        // At start the same systems are checked on every computer, Windows Intel, Windows AMD and Mac M-series, and the
        // detected one when it is another, with USB-Helper's guide. With "remember" on (#126), the operating systems and the guide picked last time instead.
        // Computer profiles, even an exact match, are never checked at start (#286).
        var remembered = Settings.RememberCheckedProfiles && Settings.CheckedOperatingSystems.Count > 0;
        // Personal use, and a first start before the welcome popup is answered: only this computer, measured.
        var personal = WelcomeAtStart || Settings.Usage == AppSettings.PersonalUsage;
        if (personal || Settings.Usage == AppSettings.MixedUsage)
        {
            IncludeThisComputer = true;
        }
        Fill(loaded, id => remembered ? WasChecked(Settings.CheckedOperatingSystems, id)
                : !personal && (Settings.Usage == AppSettings.MixedUsage ? MixedSystem.Contains(id) : ProAvSystem(id)),
            _ => false);
        LoadingStage = Strings.ReadingDevices;
    }

    /// <summary>
    /// A newer database downloaded while the app runs (#290): the menus fill in again from it with the same ticks and the
    /// same guide, as far as they are still in it, and the results are judged again. Custom is read again against the new
    /// database; when it no longer fits, USB-Helper's guide applies, as at start.
    /// </summary>
    public void ReplaceDatabase(HardwareDatabase loaded, DatabaseVersion version)
    {
        // Every tick, also on a system the guide does not cover (#453), so its note stays.
        var ticked = OperatingSystems.Concat(Computers).Where(option => option.IsChecked).Select(option => option.Profile.Id).ToHashSet();
        OperatingSystems.Clear();
        Computers.Clear();
        PlatformGroups.Clear();
        Guides.Clear();
        customOption = null;
        log.DatabaseLoaded(loaded);
        UseVersion(version);
        DatabaseErrors = [];
        OnPropertyChanged(nameof(DatabaseErrors));
        OnPropertyChanged(nameof(HasDatabaseErrors));
        Fill(loaded, ticked.Contains, ticked.Contains);
        KeepCheckedProfiles();
        if (!IsLoading)
        {
            Refresh(); // While loading, the tree's load judges it.
        }
    }

    // Checked at start on every computer, besides the detected platform.
    private static readonly string[] AlwaysChecked = ["windows-intel", "windows-amd", "macos-apple-silicon"];

    /// <summary>The first start of a new install or of a version with the welcome popup: it is shown once the window is.</summary>
    public bool WelcomeAtStart { get; set; }

    private bool ProAvSystem(string id) => id == identity.Platform || AlwaysChecked.Contains(id);

    // The welcome popup's "Mixed Personal & Pro AV", besides this computer (owner 2026-12-29). ARM and Linux stay off.
    private static readonly string[] MixedSystem = [.. AlwaysChecked, "macos-intel"];

    /// <summary>
    /// The welcome popup's choice that the ticks match, as an <see cref="AppSettings.Usage"/> value; null when they match
    /// none, and while the database is not read yet.
    /// </summary>
    public string? StartingPoint
    {
        get
        {
            if (OperatingSystems.Count == 0 || Computers.Any(option => option.IsChecked))
            {
                return null;
            }
            bool Ticked(Func<string, bool> system) => OperatingSystems.All(option => option.IsChecked == system(option.Profile.Id));
            if (IncludeThisComputer)
            {
                return Ticked(_ => false) ? AppSettings.PersonalUsage : Ticked(MixedSystem.Contains) ? AppSettings.MixedUsage : null;
            }
            return Ticked(ProAvSystem) ? AppSettings.ProAvUsage : null;
        }
    }

    /// <summary>
    /// The welcome popup's answer; null when it was closed. A choice sets the ticks at once and is kept for later starts.
    /// Closing it at the first start keeps what is shown, this computer only, and it is not asked again.
    /// </summary>
    public void ChooseUsage(string? usage)
    {
        var first = WelcomeAtStart;
        WelcomeAtStart = false;
        if (usage == null)
        {
            if (first)
            {
                Settings.Usage = AppSettings.PersonalUsage;
            }
            return;
        }
        Settings.Usage = usage;
        Func<string, bool> system = usage switch
        {
            AppSettings.ProAvUsage => ProAvSystem,
            AppSettings.MixedUsage => MixedSystem.Contains,
            _ => _ => false,
        };
        Batch(() =>
        {
            IncludeThisComputer = usage != AppSettings.ProAvUsage;
            foreach (var option in OperatingSystems)
            {
                option.IsChecked = system(option.Profile.Id);
            }
            foreach (var option in Computers)
            {
                option.IsChecked = false;
            }
        });
    }

    /// <summary>
    /// This computer, judged with what it measures, is one of the systems. On at start for personal use, else off: only
    /// the ticked systems are judged, as database values (general troubleshooting), and the computer's own hubs are not
    /// counted, drawn or named.
    /// </summary>
    public bool IncludeThisComputer
    {
        get;
        set
        {
            if (!SetField(ref field, value))
            {
                return;
            }
            SetViewingText();
            OnPropertyChanged(nameof(StatusScope));
            if (Roots.Count > 0)
            {
                Refresh();
            }
        }
    }

    /// <summary>The computer's own hubs are counted: this computer is measured. A simulated laptop is its own result row (#774).</summary>
    private bool MeasuringComputer => IncludeThisComputer;

    /// <summary>The database format in use (#334), set at start: an update of this format replaces the database.</summary>
    public int DatabaseFormat { get; set; } = DatabaseFormats.Newest;

    /// <summary>The other formats built into the app, not used (#389), for the marker's hover.</summary>
    public IReadOnlyList<int> OtherFormats { get; set; } = [];

    /// <summary>The database marker (#389): "Database v4 · 2026-11-24 (abc1234)", or "Database v4" when the commit is unknown.</summary>
    public string DatabaseMarker => DatabaseVersion?.Marker(DatabaseFormat)
        ?? string.Format(CultureInfo.CurrentCulture, Strings.DatabaseMarkerUnknown, DatabaseFormat);

    /// <summary>The marker's hover: format, where it came from, the commit and the other formats; null when unknown.</summary>
    public string? DatabaseMarkerDetail => DatabaseVersion?.MarkerDetail(DatabaseFormat, OtherFormats);

    /// <summary>Which database is in use (#290); null when the build did not record it.</summary>
    public DatabaseVersion? DatabaseVersion { get; private set; }

    private void UseVersion(DatabaseVersion? version)
    {
        DatabaseVersion = version;
        OnPropertyChanged(nameof(DatabaseVersion));
        OnPropertyChanged(nameof(DatabaseMarker));
        OnPropertyChanged(nameof(DatabaseMarkerDetail));
        if (version != null)
        {
            log.Add($"Database in use: v{DatabaseFormat}, {version.LogText}");
        }
    }

    // The menus from the database, with the ticks by profile id and the guide picked in the settings.
    private void Fill(HardwareDatabase? loaded, Func<string, bool> platformTicked, Func<string, bool> computerTicked)
    {
        AddOptions(OperatingSystems, (loaded?.Platforms.Values ?? []).Select(profile => new ProfileOption(profile.Id, profile)
        {
            IsChecked = platformTicked(profile.Id),
        }));
        // One list (owner 2026-12-17): the laptops to simulate (#774), then the machines with known issues. Each ticked line is
        // its own result row; a laptop is judged like its platform, with its built-in hubs counted as tiers.
        var laptopOptions = SimulatedLaptop.All
            .Where(laptop => loaded?.Platforms.ContainsKey(laptop.PlatformId) == true)
            .Select(laptop =>
            {
                var id = $"simulated-{string.Concat(laptop.Name.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-'))}";
                return new ProfileOption(laptop.Name, loaded!.Platforms[laptop.PlatformId].WithId(id), laptop) { IsChecked = computerTicked(id) };
            });
        // A machine a measured laptop already stands for (same model identifier in its name) is listed once, as the laptop.
        var listed = laptopOptions.ToList();
        var fromDatabase = (loaded?.Computers.Values ?? []).Where(profile => profile.Find("model")?.Scalar is not string model
            || !listed.Any(option => option.Label.Contains($"({model},", StringComparison.OrdinalIgnoreCase)));
        AddOptions(Computers, listed.Concat(fromDatabase.Select(profile => new ProfileOption(ComputerLabel(profile), profile)
        {
            IsChecked = computerTicked(profile.Id),
        })));
        ProfileOption.KeepShortLabelsUnique([.. OperatingSystems, .. Computers]);
        ComputerList = new ComputerPicker([.. Computers], Batch);
        foreach (var group in OperatingSystems.GroupBy(option => option.Profile.Platform)
            .OrderBy(group => PlatformOrder(group.Key)).ThenBy(group => group.First().Profile.PlatformName, StringComparer.CurrentCultureIgnoreCase))
        {
            // Chips in the order of the platform file.
            PlatformGroups.Add(new PlatformGroup(group.First().Profile.PlatformName is { Length: > 0 } name ? name : group.Key,
                [.. group.OrderBy(option => loaded!.Platforms.Keys.ToList().IndexOf(option.Profile.Id))], Batch));
        }
        database = loaded;
        DeviceQuality.Levels = loaded?.Quality ?? QualityLevels.None;
        // Custom (#300) only while unlocked and its file is valid; else USB-Helper's, with the choice still kept.
        var custom = loaded != null && CustomUnlocked ? ReadCustomGuide() : null;
        // The picked guide is always kept, through restarts and updates; USB-Helper's until the user picks another.
        var picked = Settings.CheckedGuide is CustomGuide.Id ? custom ?? loaded?.DefaultGuide
            : Settings.CheckedGuide is { } id && loaded?.Guides.GetValueOrDefault(id) is { Selectable: true, Id: not Guide.BaseId } kept ? kept
            : loaded?.DefaultGuide;
        // General-purpose guides first, then the ProAV ones, each by name (owner 2026-11-17); Custom always last. The
        // hardware base is not a philosophy: it is hidden, and judges every system whatever is picked (#660). A guide with
        // selectable: false is hidden too, until its numbers are verified.
        foreach (var each in (loaded?.Guides.Values ?? []).Where(each => each.Id != Guide.BaseId && each.Selectable).OrderBy(each => each.ProAv ? 1 : 0)
            .ThenBy(each => each.Name, StringComparer.CurrentCultureIgnoreCase))
        {
            AddGuideOption(new GuideOption(each) { IsSelected = each == picked, Platforms = loaded?.Platforms });
        }
        if (loaded != null && CustomUnlocked)
        {
            AddCustomOption(custom, custom != null && custom == picked);
            ShowsConversionOffer = custom?.File == CustomGuide.FileName && !Settings.CustomConversionOffered;
        }
        SetIdentity(identity);
        guide = picked;
        OnPropertyChanged(nameof(Guide));
        OnGuideChanged();
    }

    private void AddGuideOption(GuideOption option)
    {
        option.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(GuideOption.IsSelected) && option.IsSelected)
            {
                // Custom without a valid custom.yaml opens the editor; the pick is undone when it closes unsaved.
                if (option.Guide == null)
                {
                    EditCustomGuide();
                }
                else
                {
                    Guide = option.Guide;
                }
            }
        };
        Guides.Add(option);
    }

    private void AddCustomOption(Guide? custom, bool selected)
    {
        customOption = new GuideOption(custom, OpenPhilosophyWizardCommand, EditCustomGuideCommand) { IsSelected = selected };
        AddGuideOption(customOption);
    }

    // Custom is for unlocked users only (#300).
    private bool CustomUnlocked => Entitlements.IsUnlocked(Feature.Pro);

    // Custom as a guide: the newest custom-<YYYY-MM-DD>.yaml (#401), else custom.yaml as before, which is kept and judged
    // as today until a v4 version is saved; null when there is none or it cannot be used, with the reason in the log.
    private Guide? ReadCustomGuide()
    {
        try
        {
            if (Settings.CustomGuide.ReadVersions() is { Count: > 0 } versions)
            {
                var custom = CustomGuide.LoadV4(database!, versions);
                log.Add(custom.VersionLine);
                return custom;
            }
        }
        catch (DatabaseException e)
        {
            log.Add($"Custom guide not used: {e.Errors[0].File} has {e.Errors.Count} problem(s), first: {e.Errors[0]}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log.Add($"Custom guide not used: its dated files could not be read ({e.Message})");
        }
        try
        {
            return Settings.CustomGuide.Read() is { } yaml ? CustomGuide.Load(database!, yaml) : null;
        }
        catch (DatabaseException e)
        {
            log.Add($"Custom guide not used: {CustomGuide.FileName} has {e.Errors.Count} problem(s)");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log.Add($"Custom guide not used: {CustomGuide.FileName} could not be read ({e.Message})");
        }
        return null;
    }

    // Unlocked: Custom is listed last. Locked: it is hidden and, when it was the guide, USB-Helper's applies; the choice
    // is still kept, so Custom is used again at the next start once unlocked.
    private void CustomAccessChanged()
    {
        if (database == null)
        {
            return;
        }
        if (CustomUnlocked && customOption == null)
        {
            var custom = ReadCustomGuide();
            AddCustomOption(custom, selected: false);
            ShowsConversionOffer = custom?.File == CustomGuide.FileName && !Settings.CustomConversionOffered;
        }
        else if (!CustomUnlocked && customOption != null)
        {
            Guides.Remove(customOption);
            customOption = null;
            ShowsConversionOffer = false;
            if (guide?.Id == CustomGuide.Id)
            {
                Pick(database.DefaultGuide, keep: false);
            }
        }
    }

    /// <summary>
    /// Settings → Test a philosophy file... (#376): <paramref name="yaml"/>, named <paramref name="fileName"/>, read as the
    /// database reads a philosophy. What it is when it loads; else every problem with its line.
    /// </summary>
    public string TestPhilosophyFile(string fileName, string yaml)
    {
        if (database == null)
        {
            return Strings.TestPhilosophyNoDatabase;
        }
        try
        {
            var guide = PhilosophyDraft.LoadFile(database, fileName, yaml);
            log.Add($"Philosophy file tested: {fileName} loads");
            return string.Format(CultureInfo.CurrentCulture, Strings.TestPhilosophyLoads, fileName, guide.Name,
                guide.SignedOff is { } signOff ? signOff.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "-", guide.SignedOff?.By ?? "-");
        }
        catch (DatabaseException e)
        {
            log.Add($"Philosophy file tested: {fileName} has {e.Errors.Count} problem(s)");
            return string.Format(CultureInfo.CurrentCulture, Strings.TestPhilosophyProblems, fileName, e.Errors.Count, string.Join('\n', e.Errors));
        }
    }

    // The computer the window judges for: this one, or the one in the file being viewed.
    private void SetIdentity(ComputerIdentity value)
    {
        identity = value;
        ShortHostName = ShortHostNameFor(database, value);
        HostName = HostNameFor(database, value);
        // Never "unknown": a missing maker or model is left out, and both missing leaves no text at all.
        var parts = new[] { value.Manufacturer, value.Model }.Where(part => !string.IsNullOrWhiteSpace(part)).ToList();
        DetectedComputerDetail = parts.Count == 0 ? "" : string.Format(CultureInfo.CurrentCulture, Strings.DetectedComputer, string.Join(' ', parts));
        DetectedComputer = parts.Count == 2 ? string.Format(CultureInfo.CurrentCulture, Strings.DetectedComputer, BrandAndModel(value.Manufacturer!, value.Model)) : DetectedComputerDetail;
        OnPropertyChanged(nameof(DetectedComputer));
        OnPropertyChanged(nameof(DetectedComputerDetail));
        OnPropertyChanged(nameof(ShortHostName));
        OnPropertyChanged(nameof(StatusScope));
    }

    // What this computer had when a file was opened, put back when it is closed. Live changes during the view are kept up to date in it.
    private sealed record LiveState(
        IReadOnlyList<UsbNode> Tree, IReadOnlyList<DisplayMonitor>? Monitors, Func<IReadOnlyList<DisplayMonitor>?> ReadMonitors,
        ComputerIdentity Identity, Dictionary<string, CableMark> Marks, SessionHistory History, PortTesting Ports)
    {
        public IReadOnlyList<UsbNode> Tree { get; set; } = Tree;
        public IReadOnlyList<DisplayMonitor>? Monitors { get; set; } = Monitors;
    }

    private LiveState? live;
    private string? viewedLog;
    private string? viewedOs;
    private string? viewedDiagnostics;

    /// <summary>True while a report JSON is open (owner 2026-12-22): the tree is the file's, and everything connected is ignored. Tests are off.</summary>
    public bool IsViewing => live != null;

    private DateOnly? viewedDate;

    // The file's computer is named only while "This computer" is on, as this one is.
    private void SetViewingText() => ViewingText = viewedDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) is not { } date ? null
        : IncludeThisComputer ? string.Format(CultureInfo.CurrentCulture, Strings.ViewingFile, HostName, date)
        : string.Format(CultureInfo.CurrentCulture, Strings.ViewingFileUnnamed, date);

    /// <summary>The banner: "Viewing file from ASUS ROG Strix G713RW, 2026-12-22"; null when no file is open.</summary>
    public string? ViewingText
    {
        get;
        private set => SetField(ref field, value);
    }

    /// <summary>File > Open file...: asks the window for a report JSON.</summary>
    public RelayCommand OpenFileCommand { get; }

    /// <summary>Close file, in place of Refresh while a file is open: back to this computer, live.</summary>
    public RelayCommand CloseFileCommand { get; }

    /// <summary>Why Tests is greyed out: a file is open. Null otherwise.</summary>
    public string? TestsTip => IsViewing ? Strings.ViewingTestsOff : null;

    /// <summary>The label of the button that was Refresh: "Close file" while a file is open.</summary>
    public string RefreshOrCloseLabel => IsViewing ? "✕ " + Strings.CloseFile : Strings.Refresh + (OperatingSystem.IsMacOS() ? " ⌘R" : " Ctrl+R");

    /// <summary>The sidebar's Refresh button: Refresh normally, Close file while a file is open.</summary>
    public RelayCommand RefreshOrCloseCommand { get; }

    /// <summary>
    /// Opens a report or setup JSON for viewing. Returns null when it worked, else the reason it did not (the file is then not
    /// opened and nothing changes). Old files load: <see cref="SetupFile.FromJson"/> reads every format of the file.
    /// </summary>
    public string? OpenFile(string fileName, string json)
    {
        if (database == null)
        {
            return Strings.CompareSetupNoDatabase;
        }
        SetupFile setup;
        try
        {
            json = ReportSeal.Open(json, ReportFileKey);
            setup = SetupFile.FromJson(json);
        }
        catch (Exception e) when (e is System.Text.Json.JsonException or NotSupportedException or ArgumentException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            // A parser's own message is about the file's format, which means nothing to people.
            var why = e is System.Text.Json.JsonException or InvalidOperationException or KeyNotFoundException ? Strings.NotASetupFile : e.Message;
            return string.Format(CultureInfo.CurrentCulture, Strings.ViewFileFailed, fileName, why);
        }
        if (live == null)
        {
            live = new LiveState(tree, monitors, readMonitors, identity, new Dictionary<string, CableMark>(marks), history, ports);
        }
        // The log and the raw data of the file travel with it, so saving it again keeps them (null when the file has none).
        using (var document = System.Text.Json.JsonDocument.Parse(json))
        {
            var root = document.RootElement;
            viewedLog = root.ValueKind == System.Text.Json.JsonValueKind.Object && root.TryGetProperty("log", out var logText) && logText.ValueKind == System.Text.Json.JsonValueKind.String ? logText.GetString() : setup.Log;
            viewedOs = setup.HostOs ?? (root.ValueKind == System.Text.Json.JsonValueKind.Object && root.TryGetProperty("computer", out var machine) && machine.ValueKind == System.Text.Json.JsonValueKind.Object
                && machine.TryGetProperty("os", out var system) && system.ValueKind == System.Text.Json.JsonValueKind.String ? system.GetString() : null);
            viewedDiagnostics = root.ValueKind == System.Text.Json.JsonValueKind.Object && root.TryGetProperty("diagnostics", out var raw) && raw.ValueKind == System.Text.Json.JsonValueKind.Object ? raw.GetRawText() : null;
        }
        history = new SessionHistory();
        ports = new PortTesting();
        marks.Clear();
        foreach (var (id, mark) in setup.Marks)
        {
            marks[id] = mark;
        }
        var displays = setup.Displays;
        readMonitors = () => displays;
        SetIdentity(setup.Computer);
        viewedDate = setup.Date;
        SetViewingText();
        controllerSizes = [];
        selectedControllerId = null;
        following = true;
        Aliveness.Paused = true; // the live line stops; plugging and unplugging are ignored until the file is closed
        log.Add($"Viewing file {fileName}");
        // The log shows the file's, and what judging the file writes is not kept: this computer's log stays its own.
        log.Hold();
        Log.Show(viewedLog ?? "");
        tree = setup.Controllers;
        history.Record(tree);
        OnViewingChanged();
        Refresh(displays);
        return null;
    }

    /// <summary>
    /// The README pictures: the computer and setup of a setup file shown as if they were this one, with no file open, so the window looks
    /// like the app running on that computer. Nothing is judged or kept differently from a real read.
    /// </summary>
    internal void ShowExample(string json)
    {
        var setup = SetupFile.FromJson(json);
        var displays = setup.Displays;
        readMonitors = () => displays;
        // Nothing of the machine that really runs the app may be left: its devices would show as unplugged ("missing"), its own
        // system (a Linux runner) would be ticked and judged, and both would show in the log.
        foreach (var option in OperatingSystems)
        {
            option.IsChecked = AlwaysChecked.Contains(option.Profile.Id) || option.Profile.Id == setup.Computer.Platform;
        }
        tree = [];
        history = new SessionHistory();
        ports = new PortTesting();
        log.Clear();
        log.SessionStarted(AppVersion.Current);
        SetIdentity(setup.Computer);
        Load(setup.Controllers, displays);
    }

    /// <summary>Closes the open file and shows this computer again, with what happened meanwhile.</summary>
    public void CloseFile()
    {
        if (live is not { } saved)
        {
            return;
        }
        live = null;
        viewedLog = null;
        viewedOs = null;
        viewedDiagnostics = null;
        viewedDate = null;
        SetViewingText();
        history = saved.History;
        ports = saved.Ports;
        marks.Clear();
        foreach (var (id, mark) in saved.Marks)
        {
            marks[id] = mark;
        }
        readMonitors = saved.ReadMonitors;
        SetIdentity(saved.Identity);
        controllerSizes = [];
        selectedControllerId = null;
        following = true;
        tree = saved.Tree;
        Aliveness.Paused = false;
        log.Release();
        Log.Show(null);
        log.Add("Closed the file; back to this computer");
        OnViewingChanged();
        Refresh(saved.Monitors);
        // Watching starts again with what is plugged in now, not with what was plugged in when the file was opened.
        RequestRefresh(clearLog: false, logged: false);
    }

    private void OnViewingChanged()
    {
        OnPropertyChanged(nameof(IsViewing));
        OnPropertyChanged(nameof(RefreshOrCloseLabel));
        OnPropertyChanged(nameof(TestsTip));
        RefreshCommand.Refresh();
        RefreshOrCloseCommand.Refresh();
        CloseFileCommand.Refresh();
        CopyTreeCommand.Refresh();
        ExportSetupCommand.Refresh();
        ExportProfileCommand.Refresh();
    }

    /// <summary>
    /// Settings → Compare with a setup file... (#523): this computer's setup against <paramref name="json"/>, another
    /// machine's setup.json, every philosophy and system. "Identical", or each difference with its reason.
    /// </summary>
    public string CompareSetupFile(string fileName, string json)
    {
        if (database == null)
        {
            return Strings.CompareSetupNoDatabase;
        }
        try
        {
            var other = SetupFile.FromJson(ReportSeal.Open(json, ReportFileKey));
            var differences = SetupComparison.Differences(database, Setup(DateOnly.FromDateTime(DateTime.Now), AppVersion.Current), Strings.CompareSetupThis, other, fileName);
            log.Add($"Setup compared with {fileName}: {(differences.Count == 0 ? "identical" : $"{differences.Count} difference(s)")}");
            return differences.Count == 0
                ? string.Format(CultureInfo.CurrentCulture, Strings.CompareSetupIdentical, fileName)
                : string.Format(CultureInfo.CurrentCulture, Strings.CompareSetupDiffers, fileName, differences.Count, string.Join('\n', differences));
        }
        catch (Exception e) when (e is System.Text.Json.JsonException or NotSupportedException or ArgumentException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            return e is System.Text.Json.JsonException or InvalidOperationException or KeyNotFoundException
                ? string.Format(CultureInfo.CurrentCulture, Strings.ViewFileFailed, fileName, Strings.NotASetupFile)
                : e.Message;
        }
    }

    /// <summary>The Custom entry's Wizard... link (#402, #432): the philosophy wizard, on the draft kept from last time.</summary>
    public RelayCommand OpenPhilosophyWizardCommand => field ??= new RelayCommand(OpenPhilosophyWizard);

    // The wizard's draft (#387): next to settings.json; in memory only when the settings are.
    private string? WizardDraftPath => Settings.CustomGuide.Path is { } path ? System.IO.Path.Combine(System.IO.Path.GetDirectoryName(path)!, "philosophy-draft.json") : null;

    private string? wizardDraft;

    private void OpenPhilosophyWizard()
    {
        if (database == null || !CustomUnlocked)
        {
            return;
        }
        string? json = wizardDraft;
        try
        {
            json = WizardDraftPath is { } path && File.Exists(path) ? File.ReadAllText(path) : wizardDraft;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log.Add($"Philosophy wizard draft not read: {e.Message}");
        }
        // The draft is where the user left off; else the dated Custom in use (#432), as a new version dated today.
        PhilosophyWizardViewModel wizard;
        if (json == null && customOption?.Guide is { Format: >= 4 } custom && custom.File != CustomGuide.FileName)
        {
            wizard = PhilosophyWizardViewModel.From(PhilosophyDraft.From(custom), database);
            wizard.SignDate = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }
        else
        {
            wizard = PhilosophyWizardViewModel.FromDraft(json, database);
        }
        ShowWizard(wizard);
    }

    private void ShowWizard(PhilosophyWizardViewModel wizard)
    {
        wizard.Saver = SaveCustomVersion;
        Window?.ShowPhilosophyWizard(wizard);
    }

    /// <summary>
    /// The one-time offer (#432): an old custom.yaml is Custom, there is no dated version yet, and the offer was not shown
    /// before. Shown at start; either answer keeps that it was shown.
    /// </summary>
    public bool ShowsConversionOffer
    {
        get;
        private set => SetField(ref field, value);
    }

    /// <summary>Convert...: the wizard, filled in from the old custom.yaml; it is saved as a dated version.</summary>
    public RelayCommand ConvertCustomCommand => field ??= new RelayCommand(() =>
    {
        if (database != null && CustomUnlocked && customOption?.Guide is { } old && old.File == CustomGuide.FileName)
        {
            ConversionAnswered();
            ShowWizard(PhilosophyWizardViewModel.FromV3(old, database));
        }
    });

    /// <summary>Not now: the offer is not shown again; "Edit raw file..." still edits the old file.</summary>
    public RelayCommand NotNowCommand => field ??= new RelayCommand(ConversionAnswered);

    private void ConversionAnswered()
    {
        ShowsConversionOffer = false;
        Settings.ConversionOffered();
    }

    // The wizard's Save as Custom (#403): custom-<date>.yaml next to the settings, checked with the older versions as the
    // app reads them at start, then used as Custom; null when saved, else why not. custom.yaml is never changed.
    private string? SaveCustomVersion(string fileName, string yaml)
    {
        try
        {
            var versions = Settings.CustomGuide.ReadVersions().ToDictionary(each => each.Key, each => each.Value);
            versions[fileName] = yaml;
            var custom = CustomGuide.LoadV4(database!, versions);
            Settings.CustomGuide.SaveVersion(fileName, yaml);
            log.Add($"Custom guide saved to {fileName} by the philosophy wizard");
            log.Add(custom.VersionLine);
            if (customOption != null)
            {
                customOption.Guide = custom;
            }
            Guide = custom;
            return null;
        }
        catch (DatabaseException e)
        {
            return string.Format(CultureInfo.CurrentCulture, Strings.WizardCustomNotSaved, e.Errors[0]);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return string.Format(CultureInfo.CurrentCulture, Strings.WizardCustomNotSaved, e.Message);
        }
    }

    /// <summary>The wizard closed (#402): its answers are kept as the draft it opens on next time, or the draft is removed.</summary>
    public void PhilosophyWizardClosed(PhilosophyWizardViewModel wizard, bool keepDraft)
    {
        wizardDraft = keepDraft ? wizard.DraftJson() : null;
        try
        {
            if (WizardDraftPath is not { } path)
            {
                return;
            }
            if (keepDraft)
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
                File.WriteAllText(path, wizardDraft);
            }
            else if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log.Add($"Philosophy wizard draft not saved: {e.Message}");
        }
    }

    /// <summary>The Custom entry's Edit raw file... link (#300); also picking Custom before a valid custom.yaml exists.</summary>
    public RelayCommand EditCustomGuideCommand => field ??= new RelayCommand(EditCustomGuide);

    private void EditCustomGuide()
    {
        if (database == null || !CustomUnlocked)
        {
            return;
        }
        Window?.ShowCustomGuide(new CustomGuideViewModel(database, Settings.CustomGuide, Entitlements.LicensedTo, UseCustomGuide));
    }

    // A valid custom.yaml was saved: Custom is the guide from now on.
    private void UseCustomGuide(Guide custom)
    {
        log.Add($"Custom guide saved to {Settings.CustomGuide.Path ?? CustomGuide.FileName}");
        // A dated Custom file (#401) is used in place of custom.yaml, after a save of custom.yaml too, as at every start.
        if (ReadCustomGuide() is { } inUse && inUse.File != CustomGuide.FileName)
        {
            log.Add($"Custom stays {inUse.File}: a dated Custom file is used in place of {CustomGuide.FileName} (#401)");
            custom = inUse;
        }
        if (customOption != null)
        {
            customOption.Guide = custom;
        }
        Guide = custom;
    }

    /// <summary>
    /// The Custom editor closed (#300): the menu shows the guide that applies again, so Custom picked and closed unsaved
    /// is not left ticked.
    /// </summary>
    public void CustomGuideClosed()
    {
        foreach (var option in Guides)
        {
            option.IsSelected = option.Guide != null && option.Guide == guide;
        }
    }

    /// <summary>The USB tree is read; the display count is read next, off the UI thread.</summary>
    public void ReadingDisplays() => LoadingStage = Strings.ReadingDisplays;

    /// <summary>What the window is reading while <see cref="IsLoading"/>.</summary>
    public string LoadingStage
    {
        get => loadingStage;
        private set => SetField(ref loadingStage, value);
    }

    // Every file of the selected guide and of its fallback: findings name them as sources.
    private IEnumerable<string> GuideFiles()
    {
        for (var each = Guide; each != null; each = each.Fallback)
        {
            foreach (var file in each.Files)
            {
                yield return file;
            }
        }
    }

    private static string ComputerLabel(ResolvedProfile profile)
    {
        var reported = $"{profile.Find("manufacturer")?.Scalar} {profile.Find("model")?.Scalar}";
        return profile.Find("name")?.Scalar is string name ? $"{name} ({reported})" : $"{reported} ({profile.Id})";
    }

    /// <summary>
    /// The connected computer's profile (#368): its own computer file when the database has one, else its operating
    /// system and chip; null when neither is known. It is judged with what this computer measures.
    /// </summary>
    private ResolvedProfile? ThisComputerProfile =>
        database == null || !IncludeThisComputer ? null
        : !string.IsNullOrWhiteSpace(identity.Manufacturer) && !string.IsNullOrWhiteSpace(identity.Model)
            && database.Computers.TryGetValue(ComputerProfileId.From(identity.Manufacturer, identity.Model), out var computer) ? computer
        : identity.Platform != null ? database.Platforms.GetValueOrDefault(identity.Platform) : null;

    // The matching computer profile's readable name, else manufacturer and model as reported, else the machine name.
    private static string HostNameFor(HardwareDatabase? database, ComputerIdentity identity)
    {
        var reported = string.Join(' ', new[] { identity.Manufacturer, identity.Model }.Where(part => !string.IsNullOrWhiteSpace(part)));
        return ProfileNameFor(database, identity) ?? (reported.Length > 0 ? reported : identity.MachineName ?? Strings.ThisComputer);
    }

    // The same in the window (#538): brand and model, short; the name above when the brand or model is not reported.
    private static string ShortHostNameFor(HardwareDatabase? database, ComputerIdentity identity) =>
        string.IsNullOrWhiteSpace(identity.Manufacturer) || string.IsNullOrWhiteSpace(identity.Model) ? HostNameFor(database, identity)
        : BrandAndModel(identity.Manufacturer, ProfileNameFor(database, identity) ?? identity.Model);

    // The matching computer profile's readable name; null when the database has no file for this computer.
    private static string? ProfileNameFor(HardwareDatabase? database, ComputerIdentity identity) =>
        database != null && !string.IsNullOrWhiteSpace(identity.Manufacturer) && !string.IsNullOrWhiteSpace(identity.Model)
            && database.Computers.TryGetValue(ComputerProfileId.From(identity.Manufacturer, identity.Model), out var profile)
            && profile.Find("name")?.Scalar is string name ? name : null;

    /// <summary>
    /// The connected computer's result (#368), judged with its measured values, shown above the ticked systems; null when
    /// the database knows neither the computer nor its operating system.
    /// </summary>
    public StatusRow? ThisComputerRow { get; private set; }

    /// <summary>The status panel's groups (#1475), in their order.</summary>
    public IReadOnlyList<ResultSection> Sections { get; } =
        [new(Strings.SectionThisComputer), new(Strings.SectionSystems), new(Strings.SectionSimulated)];

    /// <summary>Every row of <see cref="Sections"/>, top to bottom.</summary>
    public IEnumerable<OutcomeRow> OutcomeRows => Sections.SelectMany(section => section.Rows);

    /// <summary>The findings that are about the setup: those not already said under a system.</summary>
    public IEnumerable<FindingItem> SetupFindings => Findings.Where(finding => !finding.UnderRow
        && !(finding.Detected && changedConnections.Contains(finding.SubjectId) && finding.Message.StartsWith("Disconnected", StringComparison.Ordinal)));

    // How many of the judged systems are over a limit, and how many there are.
    private (int Over, int All) overLimit;

    private List<PanelRow> panelRows = [];

    // The devices with a Disconnected or Reconnected line of their own, so their findings are not listed twice.
    private readonly HashSet<string> changedConnections = [];

    // How many problems show before "Show all".
    private const int FirstProblems = 3;

    private const int FirstLines = 4;

    private IReadOnlyList<Problem> problems = [];

    private bool showsAllProblems;

    /// <summary>The panel's top group (#1477): every problem once, the worst first.</summary>
    public IReadOnlyList<Problem> Problems => showsAllProblems ? problems
        : [.. problems.Take(FirstProblems).Select(problem => problem with { Lines = [.. problem.Lines.Take(FirstLines)] })];

    public bool HasProblems => problems.Count > 0;

    public bool HasMoreProblems => problems.Count > FirstProblems || problems.Any(problem => problem.Lines.Count > FirstLines);

    public string MoreProblemsText => showsAllProblems ? Strings.ProblemsShowFewer
        : string.Format(CultureInfo.CurrentCulture, Strings.ProblemsShowAll, problems.Sum(problem => problem.Lines.Count));

    public RelayCommand ToggleProblems => toggleProblems ??= new RelayCommand(() =>
    {
        showsAllProblems = !showsAllProblems;
        OnProblemsChanged();
    });

    private RelayCommand? toggleProblems;

    private void OnProblemsChanged()
    {
        OnPropertyChanged(nameof(Problems));
        OnPropertyChanged(nameof(HasProblems));
        OnPropertyChanged(nameof(HasMoreProblems));
        OnPropertyChanged(nameof(MoreProblemsText));
    }

    // One thing that is wrong, before things with the same cause are put together.
    private sealed record Fault(string Cause, string Subject, string Color, int Rank, IReadOnlyList<OutcomeIssue> Lines);

    private void BuildProblems()
    {
        var faults = new List<Fault>();
        // Limits and no MST: per thing, one line per different reason, naming who it is true for.
        var said = panelRows.SelectMany(row => row.Issues.Select(issue => (Row: row, Issue: issue))).ToList();
        foreach (var subject in said.GroupBy(each => each.Issue.Subject.Length > 0 ? each.Issue.SubjectId : each.Issue.Why))
        {
            // One line per reason; the tiers of one limit are one line, "Tier 6, or 7 on macOS M-series (recommended limit 5)".
            var lines = subject.GroupBy(each => TierReason(each.Issue.Why) is { } tier ? tier.Limit : each.Issue.Why).Select(reason =>
            {
                var issue = reason.First().Issue;
                var counted = reason.Where(each => each.Issue.Counted != null).GroupBy(each => each.Issue.Counted!).ToList();
                // Everyone whose result says it, also a quiet row that shows no reason of its own (the MST chain warning).
                List<PanelItem> Who(OutcomeIssue one) => [.. panelRows.Where(row => one.Why == Strings.OutcomeNoMstWhy
                        ? row.Item.Report.NoMstMonitors.Contains(one.SubjectId)
                        : row.Item.Report.Findings.Any(finding => finding.SubjectId == one.SubjectId && finding.Brief == one.Text))
                    .Select(row => row.Item)];
                var who = reason.Select(each => each.Issue).DistinctBy(each => each.Text).SelectMany(Who).Distinct().ToList();
                var tiers = reason.Select(each => (Tier: TierReason(each.Issue.Why)?.Tier, each.Issue))
                    .Where(each => each.Tier != null).GroupBy(each => each.Tier!.Value, each => each.Issue).OrderBy(same => same.Key).ToList();
                string shown;
                if (tiers.Count > 1)
                {
                    var higher = tiers.Skip(1).Select(same => string.Format(CultureInfo.CurrentCulture, Strings.ProblemOrTier, same.Key,
                        Affected([.. same.DistinctBy(each => each.Text).SelectMany(Who).Distinct()])));
                    shown = string.Format(CultureInfo.CurrentCulture, Strings.ProblemTiers, tiers[0].Key, string.Join(", ", higher), reason.Key);
                    // Whom the line is about, when that is not everyone.
                    if (Affected(who) is var names && names != Strings.ProblemAll)
                    {
                        shown = string.Format(CultureInfo.CurrentCulture, Strings.ProblemLine, shown, names);
                    }
                }
                else
                {
                    shown = string.Format(CultureInfo.CurrentCulture, Strings.ProblemLine, issue.Why.TrimEnd('.'), Affected(who));
                }
                // The first reason's words name the line, so it stays open when the results are built again.
                return new OutcomeIssue(issue.Why, issue.SubjectId, counted.Count == 0 ? null
                    : counted.Count == 1 ? counted[0].Key
                    : string.Join("\n", counted.Select(same => $"{Affected([.. same.Select(each => each.Row.Item)])}: {same.Key}")))
                {
                    Shown = shown,
                };
            }).ToList();
            // A recommendation says so in its words, and the MST warnings are no limit; anything else passed is a maximum.
            // The DisplayLink adapter is a risk, not a passed maximum, as its row says.
            static bool IsMst(string why) => why == Strings.OutcomeNoMstWhy || why.StartsWith("⚠ MST", StringComparison.Ordinal);
            static bool IsRisk(string why) => IsMst(why) || why.StartsWith("A DisplayLink adapter", StringComparison.Ordinal);
            var overMax = subject.Any(each => !IsRisk(each.Issue.Why) && !each.Issue.Why.Contains("recommended", StringComparison.Ordinal));
            var name = subject.First().Issue.Subject;
            // Only causes with a name of their own are put together, and only for devices: never the computer itself.
            var cause = name.Length == 0 ? null
                : subject.All(each => each.Issue.Why == Strings.OutcomeNoMstWhy) ? Strings.CauseNoMst
                : subject.All(each => each.Issue.Why.StartsWith("Tier ", StringComparison.Ordinal))
                    ? (overMax ? Strings.CauseTooDeep : Strings.CauseDeeperThanRecommended)
                    : null;
            faults.Add(new Fault(cause ?? subject.Key, name,
                StatusColors.Hex(overMax ? ConnectionStatus.Purple : ConnectionStatus.Orange), overMax ? 1 : 2, lines));
        }
        // Errors the system reports, and whatever no row already says.
        var found = SetupFindings.ToList();
        foreach (var finding in found)
        {
            // A device that failed to start is reported on its port too, in the same words: one thing, said once.
            var node = finding.Detected ? UsbTree.Find(tree, finding.SubjectId) : null;
            if (node is { Kind: UsbNodeKind.Port } && node.Children.Any(child => found.Any(other => other.SubjectId == child.Id && other.Message == finding.Message)))
            {
                continue;
            }
            var port = found.FirstOrDefault(other => other.Message == finding.Message && other.SubjectId != finding.SubjectId
                && UsbTree.Find(tree, other.SubjectId) is { Kind: UsbNodeKind.Port } on && on.Children.Any(child => child.Id == finding.SubjectId));
            var subjectName = !finding.Detected ? finding.Header
                : port == null ? finding.SubjectName
                : string.Format(CultureInfo.CurrentCulture, Strings.ProblemDeviceOnPort, finding.SubjectName, port.SubjectName);
            // How tried ports differ is information: a measured speed never gives a status colour.
            var (color, rank) = finding.SubjectId == "ports-tested" ? (ConnectionStatus.Grey, 4)
                : finding.Detected ? (ConnectionStatus.Purple, 1) : (ConnectionStatus.Orange, 2);
            faults.Add(new Fault(finding.Message, subjectName, StatusColors.Hex(color), rank, [new OutcomeIssue(finding.Message, finding.SubjectId)]));
        }
        faults.AddRange(Disconnected.Select(item => new Fault(item.Missing ? Strings.CauseMissing : Strings.CauseReconnected, "",
            StatusColors.Hex(item.Missing ? ConnectionStatus.Red : ConnectionStatus.Orange), item.Missing ? 0 : 3,
            [new OutcomeIssue(item.Text, item.SubjectId) { Clear = item.Clear }])));
        // Two different things with one name are told apart by a number.
        var named = faults.Where(fault => fault.Subject.Length > 0).GroupBy(fault => fault.Subject)
            .Where(same => same.Select(fault => fault.Lines[0].SubjectId).Distinct().Count() > 1)
            .ToDictionary(same => same.Key, same => same.Select(fault => fault.Lines[0].SubjectId).Distinct().ToList());
        faults = [.. faults.Select(fault => !named.TryGetValue(fault.Subject, out var ids) ? fault
            : fault with { Subject = string.Format(CultureInfo.CurrentCulture, Strings.ProblemNumbered, fault.Subject, ids.IndexOf(fault.Lines[0].SubjectId) + 1) })];
        problems = [.. faults.GroupBy(fault => (fault.Cause, fault.Rank)).Select(Entry).OrderBy(problem => problem.Rank)];
        OnProblemsChanged();
    }

    // One thing alone keeps its own name as the heading; several of one cause share the cause, each named on its line.
    private Problem Entry(IGrouping<(string Cause, int Rank), Fault> same)
    {
        var first = same.First();
        if (same.Count() == 1)
        {
            // A lone missing device still says it is missing; its line only names it and where it was.
            return new Problem(first.Subject.Length == 0 && first.Cause == Strings.CauseMissing ? Strings.CauseMissing : first.Subject,
                first.Color, first.Rank, [.. first.Lines.Select(Opened)]);
        }
        var lines = same.SelectMany(fault => fault.Lines.Select(line => Opened(new OutcomeIssue(line.Text, line.SubjectId, line.Counted)
        {
            Clear = line.Clear,
            // An error's cause is its whole message, so only the device is left to say.
            Shown = fault.Subject.Length == 0 ? line.Shown
                : line.Text == same.Key.Cause ? fault.Subject
                : string.Format(CultureInfo.CurrentCulture, Strings.ProblemDeviceLine, fault.Subject, line.Shown),
        }))).ToList();
        return new Problem(string.Format(CultureInfo.CurrentCulture, Strings.ProblemGroup, same.Key.Cause.TrimEnd('.'), same.Count()),
            first.Color, first.Rank, lines);
    }

    // A tier reason's parts: the tier, and its limit as the panel names it ("limit 7", "recommended limit 5").
    private static (int Tier, string Limit)? TierReason(string why) =>
        Regex.Match(why, @"^Tier (\d+), ((?:recommended )?limit \d+)\.") is { Success: true } match
            ? (int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture), match.Groups[2].Value)
            : null;

    // Who a reason is true for: "All", "All but macOS M-series" or the names.
    private string Affected(IReadOnlyList<PanelItem> items)
    {
        static string NameOf(PanelItem item) => item.Section switch
        {
            0 => Strings.SectionThisComputer,
            2 => item.Name,
            _ => item.System,
        };
        var named = items.Select(NameOf).Distinct().ToList();
        var others = panelRows.Select(row => NameOf(row.Item)).Distinct().Except(named).ToList();
        return others.Count == 0 && named.Count > 1 ? Strings.ProblemAll
            : others.Count is 1 or 2 && named.Count > others.Count + 1
                ? string.Format(CultureInfo.CurrentCulture, Strings.ProblemAllBut, string.Join(", ", others))
            : string.Join(", ", named);
    }

    // The reasons said under a row, so the findings below do not repeat them.
    private readonly HashSet<(string Subject, string Text)> underRows = [];

    // This computer, measured, then each ticked system: what #369 groups.
    private List<SystemOutcome> Systems(SystemsReport result, IReadOnlyList<ProfileOption> options) =>
        [.. (result.ThisComputer is { } here ? [SystemOutcome.From(ThisComputerLabel, here.Report)] : Array.Empty<SystemOutcome>())
            .Concat(result.Profiles.Select((profile, i) => SystemOutcome.From(options[i].Label, profile.Report)))];

    // The lines and issues opened by the user, kept when the results are built again (#406): a click on an issue selects
    // its device, which builds them again.
    private readonly HashSet<string> openRows = [];
    private readonly HashSet<string> openIssues = [];

    // One judged system as the panel sees it. Section: 0 this computer, 1 systems, 2 simulated computers.
    private sealed record PanelItem(int Section, string Name, string Detail, string System, DiagnosticReport Report);

    // A row before systems with the same result are put together; Rank: the worst first.
    private sealed record PanelRow(PanelItem Item, int Rank, string Word, string Color, IReadOnlyList<OutcomeIssue> Issues, string? Hint)
    {
        public string Same => Item.Section == 1
            ? $"{Item.Name}|{Word}|{Color}"
            : Item.System;
    }

    private PanelItem Panel(ProfileOption option, DiagnosticReport report)
    {
        if (OperatingSystems.Contains(option))
        {
            return option.Profile is { PlatformName: { Length: > 0 } platform, ChipName: { Length: > 0 } chip }
                ? new PanelItem(1, platform, chip, option.ShortLabel, report)
                : new PanelItem(1, option.ShortLabel, "", option.ShortLabel, report);
        }
        // A laptop's label has what it is in a bracket: "(Windows, Intel, measured)".
        var name = option.MenuLabel;
        var detail = option.Label.StartsWith(name + " (", StringComparison.Ordinal) && option.Label.EndsWith(')')
            ? option.Label[(name.Length + 2)..^1] : "";
        return new PanelItem(2, name, detail, option.ShortLabel, report);
    }

    /// <summary>
    /// The panel's rows (#1475): one per system or computer in its group, the worst first, the reasons under it: a limit
    /// or recommendation exceeded, and a display that would be duplicated (no MST). A system that is not fully known is
    /// quiet, with why behind a click. Systems of one operating system with the same result share a row.
    /// </summary>
    private void BuildOutcomeRows(IReadOnlyList<ProfileOption> options)
    {
        List<PanelItem> items =
        [
            .. lastReport.ThisComputer is { } here
                ? [new PanelItem(0, ShortHostName, "", ShortThisComputerLabel, here.Report)] : Array.Empty<PanelItem>(),
            .. lastReport.Profiles.Select((profile, i) => Panel(options[i], profile.Report)),
        ];
        var rows = items.Select(RowOf).ToList();
        panelRows = rows;
        overLimit = (rows.Count(row => row.Word == Strings.OutcomeOverLimit), rows.Count);
        underRows.Clear();
        underRows.UnionWith(rows.SelectMany(row => row.Issues).Select(issue => (issue.SubjectId, issue.Text)));
        for (var section = 0; section < Sections.Count; section++)
        {
            Sections[section].Fill(rows.Where(row => row.Item.Section == section).GroupBy(row => row.Same)
                .OrderBy(same => same.First().Rank).Select(same => Row([.. same])));
        }
    }

    private PanelRow RowOf(PanelItem item)
    {
        var report = item.Report;
        // A duplicated display's warning (#296): a predicted risk on a display the report lists as duplicated.
        bool IsMst(Finding finding) => finding.Kind == FactKind.PredictedRisk && report.NoMstMonitors.Contains(finding.SubjectId);
        var group = OutcomeGroups.Group([new SystemOutcome(item.System, report.Judged, [.. report.Findings.Where(finding => !IsMst(finding))])])[0];
        var mst = report.Findings.Where(IsMst).DistinctBy(finding => finding.SubjectId)
            .Select(finding => Opened(new OutcomeIssue(string.Format(CultureInfo.CurrentCulture, Strings.OutcomeNoMstIssue, finding.SubjectName), finding.SubjectId)
            {
                Subject = finding.SubjectName,
                Why = Strings.OutcomeNoMstWhy,
            }));
        var risks = group.Findings.Where(finding => finding.Kind != FactKind.Unknown).Select(Issue).ToList();
        // A reconnect alone is orange too, but it is no fault: it is under "Problems" and the row keeps its result.
        if (group.Kind is OutcomeKind.Unstable or OutcomeKind.PotentiallyUnstable && (risks.Count > 0 || report.Faults.Count > 0))
        {
            return new PanelRow(item, 0, risks.Count > 0 ? Strings.OutcomeOverLimit : Strings.OutcomeFault, OutcomeColor(group.Kind),
                [.. risks.Concat(mst).DistinctBy(issue => issue.Key)], null);
        }
        if (report.NoMst)
        {
            return new PanelRow(item, 1, Strings.OutcomeNoMstWord, OutcomeColor(OutcomeKind.PotentiallyUnstable), [.. mst], null);
        }
        if (group.Kind != OutcomeKind.Unknown && group.Findings.Count == 0)
        {
            return new PanelRow(item, 2, "", OutcomeColor(OutcomeKind.Good), [], null);
        }
        // The unknown that leaves a count open says most: "the computer's own hubs are unknown" before a hub's port.
        var reason = (group.Findings.FirstOrDefault(finding => finding.Kind == FactKind.Unknown && finding.CountParts.Count > 0)
            ?? group.Findings.FirstOrDefault(finding => finding.Kind == FactKind.Unknown))?.Brief ?? Strings.OutcomeNotKnownReason;
        var more = group.Findings.Count(finding => finding.Kind == FactKind.Unknown) - 1;
        return new PanelRow(item, 3, Strings.OutcomeNotFullyKnown, OutcomeColor(OutcomeKind.Unknown), [], string.Format(CultureInfo.CurrentCulture,
            more > 0 ? Strings.OutcomeNotKnownSystemMore : Strings.OutcomeNotKnownSystem, item.System, reason, more));
    }

    // A row, opened again when the user had it open (#406).
    private OutcomeRow Row(IReadOnlyList<PanelRow> same)
    {
        var first = same[0];
        var row = new OutcomeRow(first.Item.Name, string.Join(", ", same.Select(each => each.Item.Detail).Where(detail => detail.Length > 0)),
            first.Word, first.Color, [.. same.Select(each => each.Item.System)],
            [.. same.SelectMany(each => each.Issues).DistinctBy(issue => issue.Key)],
            first.Hint == null ? null : string.Join("\n", same.Select(each => each.Hint)));
        row.IsExpanded = openRows.Contains(row.Key);
        row.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(OutcomeRow.IsExpanded))
            {
                _ = row.IsExpanded ? openRows.Add(row.Key) : openRows.Remove(row.Key);
            }
        };
        return row;
    }

    private OutcomeIssue Issue(Finding finding)
    {
        var why = guide != null && finding.Brief.StartsWith($"{guide.Name}: ", StringComparison.Ordinal) ? finding.Brief[(guide.Name.Length + 2)..] : finding.Brief;
        return Opened(new OutcomeIssue(finding.Brief, finding.SubjectId, finding.CountParts.Count == 0 ? null
            : string.Format(CultureInfo.CurrentCulture, Strings.OutcomeCounted, string.Join(" + ", finding.CountParts)))
        {
            // A finding about the computer itself names each judged computer as its subject, so it has no subject here.
            Subject = finding.SubjectId == DiagnosticEvaluator.ComputerId ? "" : finding.SubjectName,
            Why = why,
        });
    }

    // An issue, opened again when the user had it open (#406).
    private OutcomeIssue Opened(OutcomeIssue issue)
    {
        issue.IsOpen = openIssues.Contains(issue.Key);
        issue.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(OutcomeIssue.IsOpen))
            {
                _ = issue.IsOpen ? openIssues.Add(issue.Key) : openIssues.Remove(issue.Key);
            }
        };
        return issue;
    }

    private static string OutcomeTitle(OutcomeKind kind) => kind switch
    {
        OutcomeKind.Good => Strings.OutcomeGood,
        OutcomeKind.Unknown => Strings.OutcomeUnknown,
        _ => Strings.OutcomeSameIssue,
    };

    private static string OutcomeColor(OutcomeKind kind) => StatusColors.Hex(kind switch
    {
        OutcomeKind.Unstable => ConnectionStatus.Purple,
        OutcomeKind.PotentiallyUnstable => ConnectionStatus.Orange,
        OutcomeKind.Unknown => ConnectionStatus.Grey,
        _ => ConnectionStatus.Green,
    });

    /// <summary>Selects the hub or device with <paramref name="id"/> in the tree, from an outcome issue (#369).</summary>
    public void SelectDevice(string id)
    {
        if (Roots.Count > 0 && Flat(Roots[0]).FirstOrDefault(item => item.Id == id) is { } item)
        {
            SelectedNode = item;
        }
    }

    /// <summary>
    /// The computer's line in the tree (#522): its name, and the hubs inside it that the system does not show but
    /// measures, from a controller's tier limit (macOS), as the count uses them. Chip and computer files are for ticked
    /// systems only, and a hub the system shows (Windows) is in the tree already. Named only when every controller
    /// gives the same number, so "counted in every tier" holds.
    /// </summary>
    private string HostLine(IReadOnlyList<UsbNode> tree) =>
        !MeasuringComputer ? HostName
        : tree.Where(controller => controller.HiddenHubs > 0).DistinctBy(controller => controller.TierLimit).ToList() is [var measured]
            && tree.All(controller => controller.HiddenHubs == measured.HiddenHubs)
            ? string.Format(CultureInfo.CurrentCulture, Strings.HostBuiltInHubs, HostName, measured.HiddenHubs, measured.TierLimit)
            : HostName;

    /// <summary>"MacBook Pro (16-inch, 2021), measured" (#368): this computer's result, wherever it is listed.</summary>
    private string ThisComputerLabel => string.Format(CultureInfo.CurrentCulture, Strings.ThisComputerMeasured, HostName);

    // The same in the window: brand and model, "ASUSTeK ROG Strix G713RW, measured".
    private string ShortThisComputerLabel => string.Format(CultureInfo.CurrentCulture, Strings.ThisComputerMeasured, ShortHostName);

    /// <summary>This computer in the window: brand and model, "ASUSTeK ROG Strix G713RW"; <see cref="HostName"/> when the brand is not known.</summary>
    public string ShortHostName { get; private set; } = "";

    /// <summary>
    /// Brand and model, short: the manufacturer's first word and the model, "ASUSTeK ROG Strix G713RW" for "ASUSTeK COMPUTER
    /// INC." and "ROG Strix G713RW"; the model alone when it starts with the brand already.
    /// </summary>
    public static string BrandAndModel(string manufacturer, string? model)
    {
        var brand = manufacturer.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.TrimEnd(',', '.') ?? "";
        return string.IsNullOrWhiteSpace(model) ? manufacturer.Trim()
            : brand.Length == 0 || model.StartsWith(brand, StringComparison.OrdinalIgnoreCase) ? model.Trim()
            : $"{brand} {model.Trim()}";
    }

    /// <summary><see cref="ThisComputerRow"/> as a list of none or one, for the panel.</summary>
    public IReadOnlyList<StatusRow> ThisComputerRows => ThisComputerRow is { } row ? [row] : [];

    /// <summary>The name of the tree's top item, this computer.</summary>
    public string HostName
    {
        get;
        private set => SetField(ref field, value);
    } = "";

    /// <summary>Platform profiles: generic limits, for computers without a profile of their own. Empty until the database is loaded.</summary>
    public ObservableCollection<ProfileOption> OperatingSystems { get; } = [];

    public ObservableCollection<ProfileOption> Computers { get; } = [];

    /// <summary>The Computers menu: grouped by brand, with a search and a tick-all per brand. Built again with the database.</summary>
    public ComputerPicker ComputerList
    {
        get;
        private set => SetField(ref field, value);
    } = new([], change => change());

    /// <summary>The operating systems of the profile menu (#286), each with a tick per chip.</summary>
    public ObservableCollection<PlatformGroup> PlatformGroups { get; } = [];

    /// <summary>The guides of the profile menu (#286), USB-Helper's first; one is picked at a time.</summary>
    public ObservableCollection<GuideOption> Guides { get; } = [];

    /// <summary>The guide whose limits apply (#285): USB-Helper's from the start; picked in the profile menu (#286).</summary>
    public Guide? Guide
    {
        get => guide;
        set => Pick(value, keep: true);
    }

    // keep: the choice is saved for the next start; not when locking falls back from Custom (#300).
    private void Pick(Guide? value, bool keep)
    {
        if (value is { Selectable: false } || !SetField(ref guide, value, nameof(Guide)))
        {
            return;
        }
        foreach (var option in Guides)
        {
            option.IsSelected = option.Guide != null && option.Guide == value;
        }
        OnGuideChanged();
        log.GuidePicked(value?.Name);
        if (value != null)
        {
            Aliveness.Switched(value.Name);
        }
        if (keep)
        {
            Settings.PickedGuide(value is { Id: not Guide.DefaultId } kept ? kept.Id : null);
        }
        KeepCheckedProfiles();
        Refresh(monitors); // #453: the displays did not change, so a switch does not read them again.
    }

    /// <summary>Which guide the results are judged by, for the status field.</summary>
    public string GuideText => guide == null ? "" : string.Format(CultureInfo.CurrentCulture, Strings.JudgedBy, GuideName);

    /// <summary>The words before the guide's name in <see cref="GuideText"/>, so the name can be a link.</summary>
    public string GuideTextBefore => guide == null ? "" : Strings.JudgedBy.Split("{0}")[0];

    /// <summary>The words after the guide's name in <see cref="GuideText"/>.</summary>
    public string GuideTextAfter => guide == null ? "" : Strings.JudgedBy.Split("{0}")[1];

    /// <summary>The guide's name in the status field; a link when <see cref="GuideLink"/> is set.</summary>
    public string GuideName => ShortName(guide?.Name ?? "");

    // #627: the texts add "philosophy" after the name, so a name that already ends in it ("My philosophy") drops it.
    private static string ShortName(string name) =>
        name.EndsWith(" philosophy", StringComparison.OrdinalIgnoreCase) ? name[..^" philosophy".Length] : name;

    /// <summary>The profile menu's button (#625, #628): always "&lt;name&gt; philosophy" for the picked guide; "Philosophy" before one is picked.</summary>
    /// <summary>The new design is chosen (owner-only test): the window shows <see cref="DesignShell"/> instead of the classic layout.</summary>
    public bool UsesDesign => Settings.ActiveTheme.Id == Themes.AppTheme.DesignId;

    public string ProfileMenuText => guide is null
        ? Strings.ProfileMenu
        : string.Format(CultureInfo.CurrentCulture, Strings.ProfileMenuFor, GuideName);

    /// <summary>The guide's own page, the first web link among its sources; null when it has none.</summary>
    public Uri? GuideLink => guide?.Link;

    public bool HasGuideLink => GuideLink != null;

    public bool HasGuideNoLink => guide != null && GuideLink == null;

    /// <summary>The selected philosophy's details behind its ⓘ button over the results (#397); null for a v3 guide.</summary>
    public GuideInfo? GuideInfo => guideInfo ??= GuideInfo.Of(guide, database?.Platforms);

    // Built once per guide (#406), not for every binding.
    private GuideInfo? guideInfo;

    public bool HasGuideInfo => GuideInfo != null;

    private void OnGuideChanged()
    {
        foreach (var option in OperatingSystems)
        {
            option.IsCovered = guide?.Covers(option.Profile) ?? true; // #418: only the operating systems the guide covers.
        }
        guideInfo = null;
        OnPropertyChanged(nameof(GuideInfo));
        OnPropertyChanged(nameof(HasGuideInfo));
        OnPropertyChanged(nameof(GuideText));
        OnPropertyChanged(nameof(GuideTextBefore));
        OnPropertyChanged(nameof(GuideTextAfter));
        OnPropertyChanged(nameof(GuideName));
        OnPropertyChanged(nameof(ProfileMenuText));
        OnPropertyChanged(nameof(NothingCheckedText));
        OnPropertyChanged(nameof(GuideLink));
        OnPropertyChanged(nameof(HasGuideLink));
        OnPropertyChanged(nameof(HasGuideNoLink));
    }

    // The profile menu's order of operating systems (#286); others after them by name.
    private static int PlatformOrder(string platform) =>
        Array.IndexOf<string>(["windows", "macos", "linux", "ubuntu", "debian", "apple-mobile", "android"], platform) is var index and >= 0 ? index : int.MaxValue;

    /// <summary>
    /// Whether a remembered tick holds for the system <paramref name="id"/> (#518): Ubuntu and Debian became Linux
    /// (#516), so a saved "ubuntu-intel" or "debian-intel" ticks "linux-intel". A removed system (Android, iPhone and
    /// iPad) has no profile to tick, so its saved tick is dropped.
    /// </summary>
    internal static bool WasChecked(IReadOnlyList<string> saved, string id) =>
        saved.Contains(id) || (id.StartsWith("linux-", StringComparison.Ordinal)
            && (saved.Contains("ubuntu-" + id["linux-".Length..]) || saved.Contains("debian-" + id["linux-".Length..])));

    private bool batching;

    // Several ticks at once (an operating system's name, #295): the setup is kept and judged once, after all of them.
    private void Batch(Action change)
    {
        batching = true;
        try
        {
            change();
        }
        finally
        {
            batching = false;
        }
        KeepCheckedProfiles();
        Refresh();
    }

    private void AddOptions(ObservableCollection<ProfileOption> list, IEnumerable<ProfileOption> options)
    {
        foreach (var option in options.OrderBy(option => option.Label, StringComparer.CurrentCultureIgnoreCase))
        {
            option.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName != nameof(ProfileOption.IsChecked))
                {
                    return; // #453: only a tick is judged again; one refresh per change, not one per property.
                }
                log.ProfileChecked(option.Label, option.IsChecked);
                if (batching)
                {
                    return; // Batch keeps and refreshes once at the end.
                }
                KeepCheckedProfiles();
                Refresh();
            };
            list.Add(option);
        }
    }

    // Kept only while "remember" is on; see SettingsViewModel.CheckedProfiles.
    private void KeepCheckedProfiles() => Settings.CheckedProfiles(
        [.. OperatingSystems.Where(option => option.IsChecked).Select(option => option.Profile.Id)]);

    // An operating system the guide does not cover is still judged: grey, not judged by the guide (#468), and named in a
    // note (#453).
    private IReadOnlyList<ProfileOption> Checked => [.. OperatingSystems.Where(option => option.IsChecked), .. Computers.Where(option => option.IsChecked)];

    /// <summary>
    /// The ticked operating systems the selected guide does not define (#453, #468), grey in the results: "OS and/or chip
    /// is not defined in the X philosophy: ..."; empty when there are none.
    /// </summary>
    public string UncoveredText { get; private set; } = "";

    public bool HasUncovered => UncoveredText.Length > 0;

    public bool NothingChecked => StatusRows.Count == 0;

    /// <summary>The hint shown when nothing is checked, naming the menu as <see cref="ProfileMenuText"/> does.</summary>
    public string NothingCheckedText => string.Format(CultureInfo.CurrentCulture, Strings.NothingChecked, ProfileMenuText);

    /// <summary>"Detected: ASUSTeK ROG Strix G713RW_G713RW": brand and model, short; the hover has <see cref="DetectedComputerDetail"/>.</summary>
    public string DetectedComputer { get; private set; } = "";

    /// <summary>"Detected: ASUSTeK COMPUTER INC. ROG Strix G713RW_G713RW": manufacturer and model as the computer reports them.</summary>
    public string DetectedComputerDetail { get; private set; } = "";

    /// <summary>A profile can only be exported when the computer reports manufacturer and model: its id comes from them.</summary>
    public bool CanExport => !IsLoading && !string.IsNullOrWhiteSpace(identity.Manufacturer) && !string.IsNullOrWhiteSpace(identity.Model);

    /// <summary>This computer as a computer profile YAML, to send to the developers.</summary>
    public string ExportProfile() =>
        ComputerProfileExport.ToYaml(identity, tree, DisplayMonitor.ExternalCount(readMonitors()), AppVersion.Current, DateOnly.FromDateTime(DateTime.Now),
            OperatingSystemName());

    // #525: the operating system and version for the computer file, "macOS 26.2.0" or "Windows 10.0.26100".
    // A file being viewed reports the system it was recorded on, never this computer's (an old file without one has none).
    private string OperatingSystemName() => live != null ? viewedOs ?? "" : LocalOperatingSystemName();

    private static string LocalOperatingSystemName() =>
        OperatingSystem.IsMacOS() ? $"macOS {Environment.OSVersion.Version.ToString(3)}"
        : OperatingSystem.IsWindows() ? $"Windows {Environment.OSVersion.Version.ToString(3)}"
        : System.Runtime.InteropServices.RuntimeInformation.OSDescription;

    /// <summary>The view that carries out the commands below; set by the main window.</summary>
    public IMainWindowActions? Window { get; set; }

    /// <summary>
    /// File > Report this machine and the button under "Computers"; enabled when <see cref="CanExport"/>. One step: this
    /// computer's profile on the clipboard, the project's "Computer profile" form in the browser with the model, platform
    /// and version filled in (#487), and a popup showing the profile with Copy and Close.
    /// </summary>
    public RelayCommand ExportProfileCommand { get; }

    private void ReportMachine() => Window?.ShowReport(ReportKind.NewMachine);

    /// <summary>File > Submit bug or request: the report popup with the type "A bug".</summary>
    public RelayCommand SubmitBugCommand { get; }

    /// <summary>The key report and export files are encrypted with; null writes them readable. Tests set it.</summary>
    internal byte[]? ReportFileKey { get; set; } = ReportKey.Value;

    /// <summary>
    /// The report: one JSON file (owner 2026-12-17) with the type, title and notes, versions, this computer's model and chip,
    /// its profile, the proof, the setup, the tree and the log. Personal data is left out, because a report goes public on
    /// GitHub: no licence email, company, room or machine name, and no serial numbers. The licence email is in the PDF only.
    /// It goes to the user's own file and is attached by hand to the GitHub issue; the app sends nothing.
    /// </summary>
    public void WriteReportJson(Stream output, ReportKind kind, string title, string notes, DateTime created, string? crashLog = null, string? diagnostics = null) =>
        WriteReportJson(output, ReportOptions.Slug(kind), title, notes, created, crashLog, diagnostics: diagnostics);

    /// <summary>The same JSON as <see cref="WriteReportJson(Stream, ReportKind, string, string, DateTime, string?)"/> with a free type: Export writes "export" (owner 2026-12-22: one full JSON everywhere).</summary>
    public void WriteReportJson(Stream output, string type, string title, string notes, DateTime created, string? crashLog = null, string? appVersion = null, string? diagnostics = null)
    {
        var version = appVersion ?? RunningVersion;
        var setup = Setup(DateOnly.FromDateTime(created), version) with { Computer = identity with { MachineName = null } };
        setup = setup with { CompanyName = null, RoomName = null, LicensedTo = null };
        var report = new Dictionary<string, object?>
        {
            ["format"] = 2,
            ["type"] = type,
            ["title"] = title.Trim(),
            ["notes"] = notes.Trim(),
            ["created"] = created.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
            ["app"] = new Dictionary<string, object?> { ["version"] = version, ["database"] = DatabaseMarker },
            ["computer"] = new Dictionary<string, object?>
            {
                ["manufacturer"] = identity.Manufacturer,
                ["model"] = identity.Model,
                ["chip"] = identity.Chip,
                ["platform"] = identity.Platform,
                ["os"] = OperatingSystemName() is { Length: > 0 } hostOs ? hostOs : null,
            },
            // The same text as a computer file in the database, when the computer reports its model.
            ["profile"] = CanExport ? ExportProfile() : null,
            // What the system reported, so a reported laptop can be checked: the same text the issue form carries.
            ["proof"] = Proof(),
            ["setup"] = System.Text.Json.Nodes.JsonNode.Parse(setup.ToJson()),
            ["tree"] = TreeText.Render(Roots[0]),
            ["log"] = WithoutPersonalData(viewedLog ?? log.Export()),
            // The log of a run that ended abnormally (crash recovery), scrubbed like the rest; null when the last run ended normally.
            ["crash_log"] = crashLog == null ? null : WithoutPersonalData(crashLog),
            // The raw system data (USB, USB4, drivers, power, displays, events) of this computer, read before the file is made
            // (DiagnosticsDump: serial numbers and user names are already out); null when it could not be read.
            ["diagnostics"] = (diagnostics ?? viewedDiagnostics) is { } dump ? System.Text.Json.Nodes.JsonNode.Parse(dump) : null,
        };
        // Apple devices' names last, over every text in the file, so one phone has one number throughout.
        var file = System.Text.Json.JsonSerializer.SerializeToNode(report)!;
        WithoutNames(file, new Dictionary<string, int>(StringComparer.Ordinal));
        var json = Encoding.UTF8.GetBytes(file.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        output.Write(ReportFileKey == null ? json : ReportSeal.Seal(json, ReportFileKey));
    }

    // A log saved as text, from the log page or the export.
    private string LogForFile(string text) => PersonalData.AppleNames(WithoutPersonalData(text), new Dictionary<string, int>());

    private static void WithoutNames(System.Text.Json.Nodes.JsonNode node, Dictionary<string, int> people)
    {
        IEnumerable<(Action<string> Set, System.Text.Json.Nodes.JsonNode? Value)> children = node switch
        {
            System.Text.Json.Nodes.JsonObject map => map.ToList().Select(pair => ((Action<string>)(text => map[pair.Key] = text), pair.Value)),
            System.Text.Json.Nodes.JsonArray list => list.ToList().Select((value, i) => ((Action<string>)(text => list[i] = text), value)),
            _ => [],
        };
        foreach (var (set, value) in children)
        {
            if (value is System.Text.Json.Nodes.JsonValue leaf && leaf.TryGetValue<string>(out var text))
            {
                set(PersonalData.AppleNames(text, people));
            }
            else if (value != null)
            {
                WithoutNames(value, people);
            }
        }
    }

    // The log names the company, licence email, room and machine name; a report leaves them out.
    private string WithoutPersonalData(string text)
    {
        return PersonalData.Log(text, [CompanyName, Entitlements.LicensedTo, identity.MachineName, Room]);
    }

    /// <summary>The measured facts of this computer, in plain lines (see <see cref="ReportProof"/>).</summary>
    private string Proof() => ReportProof.Text(tree, OperatingSystemName(), RunningVersion, DatabaseMarker);

    /// <summary>The GitHub issue form for a report, with the type and title filled in and the model and platform when known.</summary>
    public Uri ReportLink(ReportKind kind, string title)
    {
        var model = $"{identity.Manufacturer} {identity.Model}".Trim();
        var platform = string.Join(", ", new[] { identity.Platform, identity.Chip }.Where(each => !string.IsNullOrWhiteSpace(each)));
        return Submissions.Report(kind, title, model, platform, RunningVersion, kind == ReportKind.NewMachine ? Proof() : null);
    }

    /// <summary>File > Export log: the same export as the log window's button.</summary>
    public RelayCommand ExportLogCommand { get; }

    public RelayCommand ExitCommand { get; }

    public RelayCommand AboutCommand { get; }

    /// <summary>File > Settings.</summary>
    public RelayCommand SettingsCommand { get; }

    /// <summary>Help > Unlock..., the top bar's Unlock... and the status line's "Unlocked to" (#238): opens the unlock popup.</summary>
    public RelayCommand UnlockCommand { get; }

    /// <summary>File > Copy tree as text (#134): the same text the log gets.</summary>
    public RelayCommand CopyTreeCommand { get; }

    /// <summary>File > Export full setup (#135).</summary>
    public RelayCommand ExportSetupCommand { get; }

    /// <summary>
    /// The selected philosophy's recommended and max tier for a row of <paramref name="kind"/>, for the tier bar: the lowest of
    /// the rules that count tiers and apply to everything or to that kind (audio, camera), on this computer's platform (else
    /// the first ticked system's). Null when the philosophy states none.
    /// </summary>
    internal (long? Recommended, long? Max) TierLimitsFor(KindGlyph? kind)
    {
        var profile = ThisComputerProfile ?? Checked.Select(option => option.Profile).FirstOrDefault();
        if (Guide is not { Format: >= 4 } guide)
        {
            return (GuideLimits.OnBus(profile, Guide, null, "tiers.recommended").Value, GuideLimits.OnBus(profile, Guide, null, "tiers.max").Value);
        }
        IReadOnlyList<string> kinds = kind switch
        {
            KindGlyph.Camera => ["camera"],
            KindGlyph.Microphone => ["audio", "microphone"],
            KindGlyph.Speaker => ["audio", "speaker"],
            _ => [],
        };
        var rules = guide.Rules
            .Where(rule => profile == null || rule.AppliesOn(profile.Platform, profile.Chip))
            .Where(rule => rule.Devices.Count == 0 || kinds.Intersect(rule.Devices).Any())
            .Where(rule => guide.MeasureDefinitions.TryGetValue(rule.Measure, out var measure) && LimitMarks.Unit(measure) == LimitUnit.Tiers)
            .ToList();
        return (rules.Where(rule => rule.Recommended != null).Min(rule => rule.Recommended), rules.Where(rule => rule.Max != null).Min(rule => rule.Max));
    }

    /// <summary>
    /// How many tiers the computer's own hubs add in front of a row, for the tier bar's second, dotted bar: the most that any
    /// system in the verdict counts there. A measured computer is one more system beside the ticked ones and never takes their
    /// place; 0 for none.
    /// </summary>
    private Func<string, int> ComputerHubsFunc(IReadOnlyList<UsbNode> judged)
    {
        var here = ThisComputerProfile;
        // A ticked system counts its own hubs in its verdict, so the tree shows them too: a simulated laptop's built-in hubs, or the
        // hubs its chip's file gives (the strictest of the ticked ones). A ticked system that is this computer counts what this
        // computer measures, below.
        var ticked = Checked
            .Where(option => option.Laptop != null || here == null || here.Platform.Length == 0
                || option.Profile.Platform != here.Platform || option.Profile.Chip != here.Chip)
            .Select(option => option.Laptop?.BuiltInHubs ?? ChipHubs(option.Profile))
            .DefaultIfEmpty(0).Max();
        if (!MeasuringComputer)
        {
            return _ => ticked;
        }
        var paths = TopologyCounts.Paths(judged, marks);
        // What cannot be read is not 0: this computer then counts its database value, as its verdict does.
        var database = here == null ? 0 : ChipHubs(here);
        return id => Math.Max(ticked, !paths.TryGetValue(id, out var path) ? 0
            : path.ComputerHubs.Count > 0 || path.ComputerHubsMeasured ? path.ComputerHubs.Count
            : database);
    }

    private static int ChipHubs(ResolvedProfile profile) => profile.Find("computer_hubs") is { } value
        ? (int)(value.Kind == ValueKind.Mapping ? value.Fields.Values.Select(each => each.Scalar as long?).Max() ?? 0 : value.Scalar as long? ?? 0)
        : 0;

    private int MeasuredHubs(IReadOnlyList<UsbNode> judged) =>
        TopologyCounts.Paths(judged, marks).Values.Select(path => path.ComputerHubs.Count).DefaultIfEmpty(0).Max();

    /// <summary>
    /// The HOST line (owner 2026-12-26): what the tree is, and the tiers the computer adds in front of it ("+1 Tier"), if any.
    /// </summary>
    private static string HostModeText(int simulated, bool measuring, bool systems, int added, int reported)
    {
        var text = simulated == 0 ? (measuring ? Strings.HostModeThis : added > 0 ? Strings.HostModeRawAdds : Strings.HostModeRaw)
            : measuring ? Strings.HostModeMixed
            : simulated == 1 ? Strings.HostModeSimulated : Strings.HostModeSimulatedMany;
        // Ticked systems are judged together with this computer and the simulated ones, so the line names them too.
        if (systems && (measuring || simulated > 0))
        {
            text = string.Format(CultureInfo.CurrentCulture, Strings.HostWithSystems, text);
        }
        if (added == 0)
        {
            return text;
        }
        text = string.Format(CultureInfo.CurrentCulture, added == 1 ? Strings.HostTier : Strings.HostTiers, text, added);
        // "reported" only when this computer itself reports that many; a ticked system or the database may add more.
        return simulated == 0 && measuring && reported >= added ? string.Format(CultureInfo.CurrentCulture, Strings.HostReported, text) : text;
    }

    /// <summary>The raw tree's hover: what each ticked system adds; null when none does.</summary>
    private static string? AddsTip(IEnumerable<(string Name, int Hubs)> ticked)
    {
        var lines = ticked.Where(each => each.Hubs > 0).Distinct()
            .Select(each => string.Format(CultureInfo.CurrentCulture, Strings.HostAdds, each.Name, each.Hubs)).ToList();
        return lines.Count == 0 ? null : string.Join(Environment.NewLine, lines);
    }

    /// <summary>File > Show log: opens the log window, which left the top bar for the export popup.</summary>
    public RelayCommand ShowLogCommand { get; }

    /// <summary>Why the export popup cannot include the PDF report (#232), for its tooltip; null when it can.</summary>
    public string? PdfTip =>
        !Entitlements.IsUnlocked(Feature.Pro) ? Strings.ExportPdfLocked
        : Roots.Count == 0 ? Strings.ExportPdfNoTree
        : null;

    /// <summary>The room or system name the user typed (#186), for the setup export's file name. Not saved between runs.</summary>
    public string RoomName
    {
        get => roomName;
        set
        {
            SetField(ref roomName, value ?? "");
        }
    }

    private string roomName = "";

    /// <summary>
    /// <c>&lt;room or system name&gt;_YYYY-MM-DD_HH.mm.zip</c>, or <c>usb-helper_YYYY-MM-DD_HH.mm.zip</c> when no name is entered (#186);
    /// one part alone keeps its own extension instead of a zip. The save dialog lets the user change it. Characters a file
    /// name cannot hold become <c>-</c>.
    /// </summary>
    public string SaveFileName(ExportParts parts, DateTime time) => parts == ExportParts.Standards
        ? $"usb-standards_{time.ToString("yyyy-MM-dd_HH.mm", CultureInfo.InvariantCulture)}.pdf"
        : FileName(time, parts switch
        {
            ExportParts.Pdf => "pdf",
            ExportParts.Setup => "json",
            ExportParts.Screenshot => "png",
            ExportParts.Tree or ExportParts.Log => "txt",
            _ => "zip",
        });

    private string FileName(DateTime time, string extension)
    {
        var invalid = Path.GetInvalidFileNameChars().Concat(['\\', '/', ':', '*', '?', '"', '<', '>', '|']).ToHashSet();
        var room = new string(RoomName.Select(c => invalid.Contains(c) || char.IsControl(c) ? '-' : c).ToArray()).Trim();
        var stamp = time.ToString("yyyy-MM-dd_HH.mm", CultureInfo.InvariantCulture);
        return $"{(room.Length == 0 ? "usb-helper" : room)}_{stamp}.{extension}";
    }

    /// <summary>
    /// Writes the ticked <paramref name="parts"/> to <paramref name="output"/>: one part as that file alone, several as a zip
    /// of setup.json, tree.txt, screenshot.png, overview.png, log.txt and report.pdf (#135, #232, #695). The caller opens its file only
    /// after this has finished, so a file is never half written or locked while it is made. The PDF only when <see cref="PdfTip"/>
    /// allows it. A zip never fails because of the PDF: without it, the other files are still written.
    /// </summary>
    public void Export(Stream output, ExportParts parts, byte[] screenshot, DateTime created, string? appVersion = null,
        IReadOnlyList<(string Name, byte[] Content)>? extra = null, string? diagnostics = null)
    {
        var version = appVersion ?? AppVersion.Current;
        if (PdfTip != null)
        {
            parts &= ~ExportParts.Pdf;
        }
        var single = (parts & (parts - 1)) == 0 && extra is not { Count: > 0 };
        byte[]? report = null;
        if (parts.HasFlag(ExportParts.Pdf))
        {
            try
            {
                using var pdf = new MemoryStream();
                WriteReport(pdf, BrandedReport(created, version));
                report = pdf.ToArray();
            }
            catch (Exception e) when (!single)
            {
                log.Add($"PDF report could not be made: {e.Message}");
            }
        }
        List<(string Name, byte[] Content)> files = [];
        // One JSON (owner 2026-12-17): with the setup ticked, the tree and the log are inside it, so setup.json stays loadable.
        var inSetup = parts.HasFlag(ExportParts.Setup);
        if (inSetup)
        {
            // The same full JSON as Report machine (owner 2026-12-22): tree, log, profile and proof inside, no personal data.
            using var json = new MemoryStream();
            WriteReportJson(json, "export", "", "", created, appVersion: version, diagnostics: diagnostics);
            files.Add(("setup.json", json.ToArray()));
        }
        // Encrypted, the tree and log inside cannot be read, so a ticked one is also written on its own.
        var inside = inSetup && ReportFileKey == null;
        if (parts.HasFlag(ExportParts.Tree) && !inside)
        {
            files.Add(("tree.txt", Encoding.UTF8.GetBytes(TreeWithHeader())));
        }
        if (parts.HasFlag(ExportParts.Screenshot))
        {
            files.Add(("screenshot.png", screenshot));
        }
        if (parts.HasFlag(ExportParts.Log) && !inside)
        {
            files.Add(("log.txt", Encoding.UTF8.GetBytes(LogForFile(viewedLog ?? log.Export()))));
        }
        if (report != null)
        {
            files.Add(("report.pdf", report));
        }
        if (parts.HasFlag(ExportParts.Standards) && WriteStandards != null)
        {
            try
            {
                files.Add(("usb-standards.pdf", WriteStandards(created)));
            }
            catch (Exception e) when (!single)
            {
                log.Add($"USB standards PDF could not be made: {e.Message}");
            }
        }
        files.AddRange(extra ?? []);
        if (files.Count == 0)
        {
            // The PDF alone, and it became unavailable after the popup closed: no empty file is saved as a success.
            throw new InvalidOperationException(PdfTip ?? Strings.ExportNothingTicked);
        }
        if (single)
        {
            output.Write(files[0].Content);
        }
        else
        {
            SetupZip.Write(output, files);
        }
        log.Add($"Exported {string.Join(", ", files.Select(file => file.Name))}");
    }

    // The exported overview picture (#695), in points; drawn at two pixels a point.

    /// <summary>Writes the PDF report; tests replace it to make it fail.</summary>
    internal Action<Stream, ReportModel> WriteReport { get; set; } = ReportPdf.Write;

    /// <summary>
    /// Makes the USB standards PDF. It draws the page, so the window sets it, on the UI thread; without a window there is
    /// no page to draw.
    /// </summary>
    internal Func<DateTime, byte[]>? WriteStandards { get; set; }

    private ReportModel BrandedReport(DateTime created, string appVersion) =>
        Report(created, CompanyName, ReportLogo(Settings.Branding), appVersion);

    /// <summary>The logo for the PDF report (#232): the cropped vector logo when there is one, else the 512 pixel PNG.</summary>
    /// <remarks>The report has a white page, so it takes the light theme's choice (#340); null (no logo) means the name is shown.</remarks>
    public static string? ReportLogo(Branding? branding) =>
        branding?.Logo(LogoTheme.Light) is { } logo ? logo.Svg ?? logo.Pngs.GetValueOrDefault(512) : null;

    // Everything detected and found, for all controllers: each checked profile's result with every finding, the unknown
    // ones included.
    private SetupFile Setup(DateOnly date, string appVersion)
    {
        var (containerFree, displays) = SetupFile.AnonymizeContainers(Judged, monitors);
        var (controllers, anonymousMarks) = SetupFile.Anonymize(containerFree, marks);
        var options = Checked;
        IReadOnlyList<SetupResult> results = options.Count == 0
            ? [new SetupResult(null, "No profile checked", lastReport.Overall, Exported(lastReport.Counts.Findings))]
            : [.. options.Select((option, i) => new SetupResult(option.Profile.Id, option.Label, lastReport.Profiles[i].Report.Overall,
                Exported(lastReport.Profiles[i].Report.Findings)))];
        // #368: this computer's measured result, after the ticked ones.
        if (lastReport.ThisComputer is { } here)
        {
            results = [.. results, new SetupResult(here.Profile.Id, ThisComputerLabel, here.Report.Overall, Exported(here.Report.Findings))];
        }
        // #538: the machine name is exported at the owner's request, though it can be an asset or service tag.
        return new SetupFile(appVersion, date, identity, [.. options.Select(option => option.Profile.Id)], controllers, anonymousMarks, displays, results)
        {
            CompanyName = CompanyName,
            RoomName = Room,
            ComputerProfile = ThisComputerProfile is { } judgedWith ? $"{judgedWith.Id} ({judgedWith.Files[^1]})" : null,
            Database = DatabaseMarker,
            HostOs = OperatingSystemName(),
            Philosophy = guide is { Format: >= 4 } used ? used.ReportLine : guide?.Name,
        };
    }

    // #230: the company name only while branding is unlocked; the room whenever one is entered.
    private string? CompanyName => Settings.Branding?.CompanyName;

    // #916: every device the tests measured wrong gets a warning in the tree, matched by name; Clear removes them.
    private void ApplyTestWarnings()
    {
        foreach (var item in Roots.SelectMany(Flat).Where(item => item.IsDevice))
        {
            var texts = Tests.Warnings.Where(warning => warning.Device.Length > 0 && item.Text.Contains(warning.Device, StringComparison.OrdinalIgnoreCase)).Select(warning => warning.Text).ToList();
            item.ShowTestWarning(texts);
        }
    }

    // The last finished test run as report lines, only while its devices are still connected (#906): like the rest of
    // the report it says what is plugged in now, so a run on other devices is left out.
    private List<string> TestsRunLines()
    {
        // The tests of this computer say nothing about a file's computer.
        if (IsViewing || Tests.LastRun is not { } run || run.Fingerprint != Tests.CurrentFingerprint())
        {
            return [];
        }
        var head = string.Format(CultureInfo.CurrentCulture, Strings.ReportTestsRunHead, run.Start.LocalDateTime.ToString("g", CultureInfo.CurrentCulture),
            run.Target, UsbHelper.Core.AvTest.TestRun.Duration(run.Total));
        return [head, .. run.Lines];
    }

    private string? Room => RoomName.Trim() is { Length: > 0 } room ? room : null;

    // The tree for the clipboard and tree.txt, headed by the company and room (#230). The licensed email is in the PDF only
    // (owner 2026-12-17): exported files get shared.
    // The verdict follows the tree (owner 2026-12-22): free for everyone, the short text version of the PDF.
    private string TreeWithHeader() => VerdictText.WithTree(TreeText.Render(Roots[0], CompanyName, Room), Report(DateTime.Now, null, null, RunningVersion));

    private void LogCompanyAndLicence() => log.CompanyAndLicence(CompanyName, Entitlements.LicensedTo);

    private static List<SetupFinding> Exported(IEnumerable<Finding> findings) =>
        [.. findings.Select(finding => new SetupFinding(finding.Kind, finding.SubjectName, finding.Message))];

    /// <summary>
    /// The PDF setup report's content (#231): the same as the setup export, for all controllers, with every finding of
    /// every checked profile. A detected fact is listed once, without a profile.
    /// </summary>
    public ReportModel Report(DateTime created, string? companyName, string? logoPath, string appVersion)
    {
        var setup = Setup(DateOnly.FromDateTime(created), appVersion);
        var several = setup.Results.Count > 1;
        var findings = setup.Results
            .SelectMany(result => result.Findings.Select(finding => new ReportFinding(finding.Kind,
                several && finding.Kind != FactKind.DetectedFact ? result.Label : null, finding.Subject, finding.Message)))
            .Concat(portFindings.Select(finding => new ReportFinding(finding.Kind, null, finding.SubjectName, finding.Message)))
            .Distinct()
            .ToList();
        var counts = lastReport.Counts;
        var perBus = TopologyCounts.PerBus(tree, marks);
        var atLeast = TopologyCounts.Unreadable(tree).Any() || (perBus.AnyBusKnown && perBus.BusUnknown);
        IReadOnlyList<DiagnosticReport> reports = lastReport.Profiles.Count == 0 ? [counts] : [.. lastReport.Profiles.Select(result => result.Report)];
        var profiles = reports.Select((result, i) => setup.Results[i].Profile == null
            ? new ReportProfile(Strings.ReportNoProfile, StatusLabels.Of(result), [])
            : new ReportProfile(setup.Results[i].Label, StatusLabels.Of(result), ReportChecks(result))).ToList();
        if (lastReport.ThisComputer is { } measuredHere)
        {
            profiles.Add(new ReportProfile(ThisComputerLabel, StatusLabels.Of(measuredHere.Report), ReportChecks(measuredHere.Report)));
        }
        var placement = MonitorPlacement.Place(tree, monitors ?? []);
        var items = Flat(Roots[0]).ToDictionary(item => item.Id, item => item.Text);
        var displays = monitors?.Select(monitor => new ReportDisplay(monitor.Name ?? Strings.MonitorUnnamed, NodeViewModel.OutputText(monitor.Output),
            placement.Linked.FirstOrDefault(link => link.Value.Contains(monitor)).Key is { } node ? items.GetValueOrDefault(node) : null)).ToList();
        return new ReportModel(companyName, logoPath, string.IsNullOrWhiteSpace(RoomName) ? null : RoomName.Trim(), appVersion, created,
            setup.Computer, OverallLabel,
            new ReportCounts(perBus.Hubs, perBus.AnyBusKnown ? perBus.Usb2.Hubs : null, perBus.AnyBusKnown ? perBus.Usb3.Hubs : null,
                perBus.Usb4Routers, TopologyCounts.DeviceCount(tree), counts.Tiers.Actual, atLeast,
                counts.Displays.ExternalDisplays),
            profiles, displays, ReportRow.Of(Roots[0]), findings)
        {
            LicensedTo = Entitlements.LicensedTo,
            ThisComputerCompared = IncludeThisComputer,
            // The issues read as the findings do in the report: check names and "Hardware database", no files (#247).
            Outcomes = OutcomeGroups.Lines(OutcomeGroups.Group(Systems(lastReport, Checked)),
                message => ReportFindings.Readable(message, [.. Checked.SelectMany(option => option.Profile.Files).Concat(GuideFiles()).Distinct()]),
                OutcomeTitle),
            TestsRun = TestsRunLines(),
            PortsTested = ports.Tried.Count == 0 ? null : PortTesting.LogText(ports.Summary(PortsProfile(Checked.Select(option => option.Profile))), ports.Differences()),
            DatabaseFiles = [.. Checked.SelectMany(option => option.Profile.Files).Concat(GuideFiles()).Distinct()],
            Database = setup.Database,
            Philosophy = guide?.HeaderName,
            // #538: more about the computer than the window shows.
            ComputerDetails = !IncludeThisComputer ? [] : [.. new[]
            {
                setup.Computer.MachineName is { Length: > 0 } machine ? string.Format(CultureInfo.CurrentCulture, Strings.ReportMachineName, machine) : null,
                ThisComputerProfile is { PlatformName.Length: > 0 } system
                    ? string.Format(CultureInfo.CurrentCulture, Strings.ReportOsAndChip, $"{system.PlatformName} {system.ChipName}".Trim()) : null,
                // The id only: the report names no database file (#247); setup.json has the file.
                ThisComputerProfile is { } used ? string.Format(CultureInfo.CurrentCulture, Strings.ReportProfileUsed, used.Id) : null,
            }.OfType<string>()],
        };
    }

    /// <summary>
    /// A profile's checks for the report, as the app judges them: hubs, tiers and the hub chain as far as the guide counts
    /// them (#310), the displays, and disconnected devices only when there are.
    /// </summary>
    public static List<ReportCheck> ReportChecks(DiagnosticReport result)
    {
        static ConnectionStatus Status(LimitState state) => state switch
        {
            LimitState.Within => ConnectionStatus.Green,
            LimitState.Exceeded => ConnectionStatus.Purple,
            _ => ConnectionStatus.Grey,
        };
        var checks = new List<ReportCheck>();
        foreach (var (measure, label, check) in new[]
        {
            (Measure: Guide.Hubs, Label: Strings.LimitHubs, Check: result.Hubs),
            (Measure: Guide.Tiers, Label: Strings.LimitTiers, Check: result.Tiers),
            (Measure: Guide.Chain, Label: Strings.LimitChain, Check: result.Chain),
        }.Where(each => result.Counted.Contains(each.Measure)))
        {
            checks.Add(new(label, check.Limit, check.Actual, Status(check.State)));
        }
        checks.Add(new(Strings.LimitDisplays, result.Displays.MaxExternal, result.Displays.ExternalDisplays, Status(result.Displays.State)));
        if (result.Missing.Count > 0)
        {
            checks.Add(new(Strings.LimitDisconnected, null, result.Missing.Count, ConnectionStatus.Red));
        }
        return checks;
    }

    /// <summary>
    /// The pointer entered (<paramref name="item"/>) or left (null) a port box (#266): the item gets the port's hover, and
    /// the rows from the computer to that port are highlighted; leaving clears the highlight.
    /// </summary>
    public void HoverPort(NodeViewModel? item)
    {
        var path = item?.HoverPortId is { } portId ? PortConnector.PathTo(tree, portId).Append(item.Id).ToHashSet() : [];
        foreach (var row in Flat(Roots[0]))
        {
            // #370: a port row and its router row by their ports, a hub shown with its other half by either half.
            row.IsOnHoveredPath = path.Contains(row.Id) || row.GroupPortIds.Any(path.Contains) || (row.OtherHalfId is { } half && path.Contains(half));
        }
        if (item?.HoverPortId is { } id)
        {
            // A port gone since the last refresh has no hover, never a stale one.
            item.PortHover = PortConnector.Of(tree, id, ports.PartnerOf(id)) is { } connector ? PortHover.Of(connector) : null;
        }
    }

    private static IEnumerable<NodeViewModel> Flat(NodeViewModel item) => item.Children.SelectMany(Flat).Prepend(item);

    /// <summary>The settings window's content; also read by the update check.</summary>
    public SettingsViewModel Settings { get; }

    /// <summary>What is unlocked (#234). Every feature check goes through this.</summary>
    public IEntitlements Entitlements { get; }

    /// <summary>True when the top bar shows the company logo or name (#229): unlocked, and at least one is set.</summary>
    public bool ShowsBranding => Settings.Branding != null;

    /// <summary>The company name in the top bar, only when there is no logo: never both. Null when locked or none.</summary>
    public string? BrandingName => Settings.Branding is { } branding && branding.Logo(Theme) == null ? branding.CompanyName : null;

    /// <summary>
    /// The logo 64 pixels high for the top bar (32 high at 200% scale), chosen for <see cref="Theme"/> (#340); null when
    /// locked or when there is no logo. A logo that is hard to see is shown too (#390).
    /// </summary>
    public string? BrandingLogo => Settings.Branding?.Logo(Theme)?.Pngs.GetValueOrDefault(64);

    /// <summary>The app's theme now, set by the main window when the system theme changes (#340).</summary>
    public LogoTheme Theme
    {
        get => theme;
        set
        {
            if (SetField(ref theme, value))
            {
                OnPropertyChanged(nameof(BrandingName));
                OnPropertyChanged(nameof(BrandingLogo));
            }
        }
    }

    private LogoTheme theme;

    /// <summary>The unlock popup's content and the unlock text of the top bar and the status line (#238).</summary>
    public UnlockViewModel Unlock { get; }

    public IReadOnlyList<string> DatabaseErrors { get; private set; } = [];

    /// <summary>The update popup's model (#123, #131); null where the app does not check for updates.</summary>
    public UpdateViewModel? Update { get; init; }

    /// <summary>The log window's content.</summary>
    public LogViewModel Log { get; }

    /// <summary>A line in the log from the window.</summary>
    internal void Note(string message) => log.Add(message);

    /// <summary>The Tests button (#715): opens the Tests window.</summary>
    public RelayCommand ShowTestsCommand { get; }

    public bool HasDatabaseErrors => DatabaseErrors.Count > 0;

    /// <summary>True until the first USB tree arrives; the window is shown before anything is read.</summary>
    public bool IsLoading
    {
        get => isLoading;
        set
        {
            if (SetField(ref isLoading, value))
            {
                OnPropertyChanged(nameof(CanExport)); // Not before the USB tree is known.
                ExportProfileCommand.Refresh();
                RefreshCommand.Refresh();
                RefreshOrCloseCommand.Refresh(); // Or V2 stays grey after the first read.
            }
        }
    }

    /// <summary>The last move of the setup to another of the computer's ports (#342), in the status field; null for none.</summary>
    public string? PortStatus
    {
        get => portStatus;
        private set
        {
            if (SetField(ref portStatus, value))
            {
                OnPropertyChanged(nameof(HasPortStatus));
            }
        }
    }

    private string? portStatus;

    public bool HasPortStatus => PortStatus != null;

    // The same setup on another of the computer's ports (#342): a move, not a disconnect and a reconnect.
    private void NoteMove(IReadOnlyList<UsbNode> before)
    {
        if (ports.Note(before, tree) is { } move)
        {
            history.ApplyMove(move);
            // Back into the same port (#358): a replug, not a disconnect and a reconnect.
            if (move.From.Id == move.To.Id)
            {
                PortStatus = string.Format(CultureInfo.CurrentCulture, Strings.SetupReplugged, PortLabel(move.To));
                log.Add($"The setup was plugged back into {move.To.Label}.");
            }
            else
            {
                PortStatus = string.Format(CultureInfo.CurrentCulture, Strings.SetupMoved, PortLabel(move.From), PortLabel(move.To));
                log.Add($"The setup moved from {move.From.Label} to {move.To.Label}.");
            }
        }
    }

    // "Port 2 (USB-C, USB 2)" in the user's language.
    private static string PortLabel(ComputerPort port) =>
        ComputerPort.Details(port.UsbC == true ? Strings.PortUsbC : null, port.Bus switch
        {
            UsbBus.Usb2 => Strings.GuideLineUsb2,
            UsbBus.Usb3 => Strings.GuideLineUsb3,
            _ => null,
        }) is { } details
            ? string.Format(CultureInfo.CurrentCulture, Strings.PortOnBus, port.Name, details)
            : port.Name;

    // The checked computer whose file lists its ports, for the "Ports tested" total (#342).
    private static ResolvedProfile? PortsProfile(IEnumerable<ResolvedProfile> profiles) => profiles.FirstOrDefault(profile => profile.Find("ports") != null);

    // How the ports tried differ (#342), as detected facts: listed with the findings, in the log and in the report.
    private IReadOnlyList<Finding> PortFindings() =>
        [.. ports.Differences().Select(difference => new Finding(FactKind.DetectedFact, "ports-tested", Strings.ReportPortsTested,
            PortTesting.DifferenceText(difference)) { IsProblem = true })];

    /// <summary>A message shown instead of the tree, for example when detection is not available.</summary>
    public string? Notice
    {
        get => notice;
        set => SetField(ref notice, value);
    }

    /// <summary>The tree: one item, the host, with the controllers as its children. Empty until the first refresh.</summary>
    public ObservableCollection<NodeViewModel> Roots { get; } = [];

    public NodeViewModel? SelectedNode
    {
        get => selectedNode;
        set
        {
            // The Displays group and its monitors belong to no controller (#133): clicking them keeps the scope. A monitor
            // shown under a USB node (#143) is part of that controller's tree, like anything else under it.
            if (!SetField(ref selectedNode, value) || value == null)
            {
                return;
            }
            following = false; // #208: selecting anything, a monitor too, stops following.
            if (Roots.Count > 0 && !IsDisplay(value))
            {
                // Owner decision in #68: clicking a controller, or anything under it, selects that controller's tree.
                // #370: the rows are ports; a hub or device is on the controller of its tree, a port row on its first half's.
                allControllers = value == Roots[0];
                selectedControllerId = UsbTree.PathTo(tree, value.Id).FirstOrDefault()?.Id
                    ?? Roots[0].Children.FirstOrDefault(group => Contains(group, value))?.GroupControllerIds.FirstOrDefault();
                Refresh();
            }
        }
    }

    /// <summary>Clears the tree's selection and shows the status of all ports again.</summary>
    public void ShowAllPorts()
    {
        if (Roots.Count == 0)
        {
            return;
        }
        SelectedNode = null;
        following = false;
        allControllers = true;
        Refresh();
    }

    private bool IsDisplay(NodeViewModel item) =>
        Roots[0].Children.FirstOrDefault(child => child.Id == NodeViewModel.DisplaysId) is { } displays && Contains(displays, item);

    private static bool Contains(NodeViewModel item, NodeViewModel wanted) =>
        item == wanted || item.Children.Any(child => Contains(child, wanted));

    /// <summary>
    /// The selected controller (#68, #208): while the tree follows what is plugged in, the one whose ports are open; null
    /// when the computer's row is selected. Since #399 nothing else depends on it: the status field, the results and the
    /// findings always cover the whole computer.
    /// </summary>
    public string? SelectedControllerId => allControllers ? null : selectedControllerId;

    /// <summary>
    /// What the status field covers (#399): the whole computer, by its name, the same as the tree's header and its count;
    /// never a controller's own name (Windows gives it in the system's language, such as "USB-styrenhet"). Null while this
    /// computer is not measured: the result is then for the ticked systems, which the lines below name.
    /// </summary>
    public string? StatusScope => IncludeThisComputer ? string.Format(CultureInfo.CurrentCulture, Strings.StatusFor, ShortHostName) : null;

    // The device kinds selected by hand, per device id (#276): camera, audio, both or neither. Like the cable marks they
    // last until the app closes.
    private readonly Dictionary<string, UsbDeviceKind> kinds = [];

    // The guide's rules for a camera or audio device (#276), with their numbers and source, for the symbol's hover.
    private string KindLimits(UsbDeviceKind? kind, AudioDirections? audio)
    {
        var names = UsbDeviceKinds.Names(kind, audio, null);
        var lines = Guide is null ? [] : GuideLine.Lines(Guide, database?.Platforms)
            .Where(line => line.Rules.Any(rule => rule.Devices.Intersect(names).Any())).Select(line => line.Text).ToList();
        return lines.Count == 0 ? Strings.KindLimitsNone : string.Join(Environment.NewLine, lines.Prepend(Strings.KindLimitsTitle));
    }

    /// <summary>The tree as judged: each device kind selected by hand replaces what the system reports (#276).</summary>
    private IReadOnlyList<UsbNode> Judged => WithKindsIfAny(tree);

    private IReadOnlyList<UsbNode> WithKindsIfAny(IReadOnlyList<UsbNode> nodes) => kinds.Count == 0 ? nodes : WithKinds(nodes);

    private IReadOnlyList<UsbNode> WithKinds(IReadOnlyList<UsbNode> nodes) =>
        [.. nodes.Select(node => (kinds.TryGetValue(node.Id, out var kind) && node.Kind == UsbNodeKind.Device
            ? node with { DeviceKind = kind, KindByUser = true } : node) with { Children = WithKinds(node.Children) })];

    /// <summary>
    /// Selects the kind of device <paramref name="deviceId"/> by hand (#276), or removes the selection (null): the device
    /// then has the kind the system reports. Logged, and judged at once.
    /// </summary>
    public void SelectKind(string deviceId, UsbDeviceKind? kind)
    {
        if (UsbTree.Find(tree, deviceId) is not { Kind: UsbNodeKind.Device } device)
        {
            return;
        }
        log.DeviceKindSelected(device.Name, kind);
        if (kind is { } selected)
        {
            kinds[deviceId] = selected;
        }
        else
        {
            kinds.Remove(deviceId);
        }
        Refresh();
    }

    // A mark for an active cable or extender the operating system does not show, on the line from a port: it adds its
    // tiers to everything behind the port and its hubs on the port's bus (#307). Null removes the mark.
    private void Mark(string portId, CableMark? mark)
    {
        log.CableMark(UsbTree.Find(tree, portId)?.Children.FirstOrDefault()?.Name ?? portId, mark);
        if (mark == null)
        {
            marks.Remove(portId);
        }
        else
        {
            marks[portId] = mark;
        }
        Refresh();
    }

    // Reset all in a line's menu: removes every mark the user added.
    private void ResetMarks()
    {
        foreach (var portId in marks.Keys)
        {
            log.CableMark(UsbTree.Find(tree, portId)?.Children.FirstOrDefault()?.Name ?? portId, null);
        }
        marks.Clear();
        foreach (var root in Roots)
        {
            root.ClearTyped(below: true);
        }
        Refresh();
    }

    public string OverallText => string.Format(CultureInfo.CurrentCulture, Strings.Overall, OverallSentence);

    // A limit is passed, and nothing worse was observed: the box then says on how many of the judged systems.
    private bool IsOverLimit => overLimit.Over > 0 && OverallLabel is StatusLabel.ExceedsLimit or StatusLabel.AboveRecommendation;

    /// <summary>The overall result in words, "Over limit on 2 of 7": the new design's open status bar.</summary>
    public string OverallSentence => IsOverLimit
        ? string.Format(CultureInfo.CurrentCulture, Strings.StatusOverLimitOn, overLimit.Over, overLimit.All) :
        // #399: grey because a count is incomplete when any grey system has a limit to judge by.
        lastReport.Overall == ConnectionStatus.Grey && Judging(lastReport).Any(report => report.Overall == ConnectionStatus.Grey && report.HasLimit)
            ? Strings.StatusNotFullyKnown
            // #468: grey because the philosophy does not define a ticked system.
            : lastReport.Overall == ConnectionStatus.Grey && Judging(lastReport).Any(report => report.NotDefined) ? Strings.StatusNotDefined
            : StatusColors.Text(OverallLabel);

    /// <summary>The same words as <see cref="OverallSentence"/> starts with, for the closed status rail (new design).</summary>
    public string OverallWord => IsOverLimit ? Strings.OutcomeOverLimit : OverallSentence.Split(':')[0];

    /// <summary>How bad the overall result is, from 0 (green) up; a rise is a change for the worse (new design: the Tree tab blinks).</summary>
    public int OverallRank => lastReport.Overall switch
    {
        ConnectionStatus.Green => 0,
        ConnectionStatus.Grey => 1,
        ConnectionStatus.Orange => 2,
        ConnectionStatus.Purple => 3,
        _ => 4,
    };

    public string OverallColor => StatusColors.Hex(lastReport.Overall);

    // The faults and reconnects are the same on every profile (#543).
    private StatusLabel OverallLabel =>
        StatusLabels.Of(lastReport.Overall, lastReport.Counts.Faults.Count > 0, lastReport.Counts.Reconnects.Count > 0);

    /// <summary>One row per checked profile: operating systems first, then computers.</summary>
    public ObservableCollection<StatusRow> StatusRows { get; } = [];

    /// <summary>
    /// The counts table (#265) for what <see cref="StatusScope"/> names: one line per bus, USB 2 and USB 3
    /// (#298, #359), each with its own hubs and deepest tier; a bus with nothing on it shows zeros. One combined line when
    /// the operating system reports no bus at all. Empty when nothing is connected.
    /// </summary>
    public ObservableCollection<BusCountsRow> BusCountsRows { get; } = [];

    public bool HasBusCounts => BusCountsRows.Count > 0;

    /// <summary>Above the table: "Hubs: 3 (2+1)", the same as the row counter (#298), with any USB4 routers (#359); null when nothing is connected.</summary>
    public string? BusCountsHubs { get; private set; }

    /// <summary>Below <see cref="BusCountsHubs"/>: "Devices: 7" (#307), with "at least" as the row counter; null when nothing is connected.</summary>
    public string? BusCountsDevices { get; private set; }

    // The same numbers and the same "at least" as the row counter of the controller, or of the computer (NodeViewModel.Count).
    private void UpdateBusCounts(IReadOnlyList<UsbNode> scope, Func<string, int> computerHubs)
    {
        BusCountsRows.Clear();
        BusCountsHubs = null;
        BusCountsDevices = null;
        if (NodeViewModel.Count(scope, marks) is { } counted)
        {
            BusCountsHubs = NodeViewModel.HubsText(counted);
            string Cell(int number) => counted.AtLeast
                ? string.Format(CultureInfo.CurrentCulture, Strings.ReportAtLeast, number)
                : number.ToString(CultureInfo.CurrentCulture);
            BusCountsDevices = string.Format(CultureInfo.CurrentCulture, Strings.CountsDevicesLine, Cell(counted.Devices));
            // The tier as the tree's header says it, "4+1" with the computer's own hubs.
            BusCountsRow Row(string label, BusCounts counts, UsbBus? bus = null)
            {
                var tier = NodeViewModel.DeepestText(scope, marks, computerHubs, bus: bus);
                return new(label, Cell(counts.Hubs),
                    counted.AtLeast ? string.Format(CultureInfo.CurrentCulture, Strings.ReportAtLeast, tier) : tier);
            }
            if (counted.PerBus.AnyBusKnown)
            {
                BusCountsRows.Add(Row(Strings.CountsBusUsb2, counted.PerBus.Usb2, UsbBus.Usb2));
                BusCountsRows.Add(Row(Strings.CountsBusUsb3, counted.PerBus.Usb3, UsbBus.Usb3));
            }
            else
            {
                BusCountsRows.Add(Row(Strings.CountsBusAll, counted.All));
            }
        }
        OnPropertyChanged(nameof(HasBusCounts));
        OnPropertyChanged(nameof(BusCountsHubs));
        OnPropertyChanged(nameof(BusCountsDevices));
    }

    /// <summary>Devices that are gone, then devices that disconnected and came back; each can be cleared.</summary>
    public ObservableCollection<DisconnectedItem> Disconnected { get; } = [];

    /// <summary>Clears every listed device, the same as each row's Clear.</summary>
    public RelayCommand ClearAllDisconnected { get; }

    /// <summary>The heading shows only when a device is listed under it (#399).</summary>
    public bool HasDisconnected => Disconnected.Count > 0;

    /// <summary>The heading shows only when a finding is listed under it (#399).</summary>
    public bool HasFindings => Findings.Count > 0;

    public ObservableCollection<FindingItem> Findings { get; } = [];

    public void Load(IReadOnlyList<UsbNode> detected) => Load(detected, readMonitors());

    /// <param name="monitors">The active monitors, read off the UI thread; later refreshes read them again.</param>
    public void Load(IReadOnlyList<UsbNode> detected, IReadOnlyList<DisplayMonitor>? monitors)
    {
        IsLoading = false;
        if (live != null)
        {
            // A file is open: the connected devices are ignored until it is closed, then this tree is shown.
            live.Tree = detected;
            live.Monitors = monitors;
            live.History.Record(detected);
            return;
        }
        log.TreeRead(detected);
        var before = tree;
        tree = detected;
        history.Record(tree);
        NoteMove(before);
        usedDisplayReads = displayReads; // This load's displays are newer than any read still running.
        Refresh(monitors);
        LogTree();
        CopyTreeCommand.Refresh();
        ExportSetupCommand.Refresh();
        OnPropertyChanged(nameof(PdfTip));
    }

    public void Apply(IReadOnlyList<UsbChange> changes)
    {
        if (live != null)
        {
            live.Tree = UsbTree.Apply(live.Tree, changes);
            live.History.Record(live.Tree);
            return;
        }
        Aliveness.Changed(changes);
        Tests.Changed(changes, tree);
        log.Changes(tree, changes);
        var before = tree;
        tree = UsbTree.Apply(tree, changes);
        history.Record(tree);
        NoteMove(before);
        foreach (var change in changes.Where(change => change.Kind == UsbChangeKind.Reconnected))
        {
            foreach (var node in change.Node.Children)
            {
                history.Reconnect(node.Id);
            }
        }
        treeUnjudged = true;
        DisplaysReread = RereadDisplays();
    }

    /// <summary>A monitor was connected or removed (#133): the Displays group, the display count and the log follow.</summary>
    public void DisplaysChanged()
    {
        if (!IsLoading && Roots.Count > 0 && live == null)
        {
            DisplaysReread = RereadDisplays();
        }
    }

    // The tree as it looks now, after the first read and every change (#134).
    private void LogTree() => log.Add("Tree:" + Environment.NewLine + TreeText.Render(Roots[0]));

    // A tick, a setting or a new guide changes no display, so what was last read is judged again. Reading them runs
    // system_profiler on macOS, which froze the window for 300 ms at every click (#1223).
    private bool hasTierBars;

    /// <summary>Whether any row has a tier bar; without one the whole tier ruler is hidden.</summary>
    public bool HasTierBars { get => hasTierBars; private set => SetField(ref hasTierBars, value); }

    private void Refresh() => Refresh(monitors);

    /// <summary>The app reads the displays off the UI thread after a change; tests leave this off and read at once.</summary>
    internal bool ReadsDisplaysInBackground { get; set; }

    // The number of the newest display read, and of the newest one already used or made old by a load or a refresh.
    private int displayReads, usedDisplayReads;

    private bool treeUnjudged; // A USB change waits for the displays that go with it.

    /// <summary>The newest display read, for the test.</summary>
    internal Task DisplaysReread { get; private set; } = Task.CompletedTask;

    // After a display or USB change: reads the displays, then judges, so no log ever mixes a new tree with old displays.
    private async Task RereadDisplays()
    {
        var read = readMonitors;
        var mine = ++displayReads;
        var fresh = ReadsDisplaysInBackground ? await Task.Run(read) : read();
        // A newer answer is already used, or an opened file brought its own displays: this one is old.
        if (mine <= usedDisplayReads || read != readMonitors)
        {
            return;
        }
        usedDisplayReads = mine;
        if (treeUnjudged)
        {
            Refresh(fresh);
            LogTree();
        }
        else if (fresh == null ? monitors != null : monitors == null || !fresh.SequenceEqual(monitors))
        {
            var before = TreeText.Render(Roots[0]);
            Refresh(fresh);
            // Windows also reports changes nobody sees, such as a moved taskbar: log the tree only when this change shows.
            if (TreeText.Render(Roots[0]) != before)
            {
                LogTree();
            }
        }
    }

    private void Refresh(IReadOnlyList<DisplayMonitor>? monitors)
    {
        var judged = Judged; // The tree with the device kinds selected by hand (#276).
        this.monitors = monitors;
        treeUnjudged = false;
        log.Displays(monitors);
        var displays = DisplayMonitor.ExternalCount(monitors);
        var options = Checked;
        var profiles = options.Select(option => option.Profile).ToList();
        var reconnected = history.Reconnected(judged);
        var reconnectedIds = reconnected.Select(device => device.Node.Id).ToList();
        var missing = history.Missing(judged);
        var thisComputer = ThisComputerProfile;
        var all = DiagnosticEvaluator.EvaluateAll(judged, profiles, missing, displays, reconnectedIds, marks, monitors: monitors, guide: Guide,
            thisComputer: thisComputer,
            laptops: options.Where(option => option.Laptop != null).ToDictionary(option => option.Profile.Id, option => option.Laptop!));
        lastReport = all;
        // Each port tried keeps its last result (#342); how the ports differ is a finding, and the summary goes to the
        // exported log and the report.
        ports.Update(judged, all.Connections);
        portFindings = PortFindings();
        log.PortsTested(PortTesting.LogText(ports.Summary(PortsProfile(profiles)), ports.Differences()), [.. portFindings.Select(finding => finding.Message)]);
        // The log gets every finding of every checked profile for all controllers, the unknown ones included.
        // #368: this computer's measured result is logged too, under its own name.
        var thisComputerFindings = all.ThisComputer is { } measured
            ? measured.Report.Findings.Select(finding => ((string?)ThisComputerLabel, finding)) : [];
        log.Findings((options.Count == 0
            ? all.Counts.Findings.Select(finding => ((string?)null, finding))
            : all.Profiles.SelectMany((result, i) => result.Report.Findings.Select(finding => ((string?)options[i].Label, finding))))
            .Concat(thisComputerFindings));
        // The tree needs only each line's worst status and the missing devices, which are the same for every profile.
        // A display duplicated for lack of MST on any checked system gets the "⚠ MST" warning in the tree.
        var lines = all.Counts with
        {
            Connections = all.Connections,
            NoMstMonitors = Judging(all).SelectMany(report => report.NoMstMonitors).ToHashSet(),
        };
        // Owner 2026-12-21: measuring this computer or simulating a laptop never moves the real tree. The depths stay the raw
        // ones; the computer's own hubs are added to a row's text as "Tier 3+1" and drawn as the dotted bar.

        // Owner decision in #68, since #399 only for which ports are open: at start, and when it is gone, the controller with the most connected hubs and devices (built-in hubs not counted) is selected; on a
        // tie the first.
        // Owner decision in #208: while following, a controller that grew and now has strictly more connected hubs and
        // devices than the selected one is selected; several: the biggest, on a tie the first. The selected controller
        // stays when it shrinks, so a brief drop does not jump away and its disconnected devices stay in view.
        // #212: for following, a controller's size counts its disconnected devices too, so a dropped dock keeps its place
        // against a small device plugged in elsewhere. The busiest pick above (#68) counts connected ones only.
        var connected = judged.ToDictionary(controller => controller.Id, controller => TopologyCounts.Depths([controller]).Count);
        var sizes = judged.ToDictionary(controller => controller.Id,
            controller => connected[controller.Id] + missing.Count(device => device.AncestorIds.Contains(controller.Id)));
        if (!allControllers && judged.All(controller => controller.Id != selectedControllerId))
        {
            selectedControllerId = judged.MaxBy(controller => connected[controller.Id])?.Id;
        }
        else if (following && selectedControllerId != null)
        {
            var current = sizes[selectedControllerId];
            selectedControllerId = judged
                .Where(controller => sizes[controller.Id] > controllerSizes.GetValueOrDefault(controller.Id) && sizes[controller.Id] > current)
                .MaxBy(controller => sizes[controller.Id])?.Id ?? selectedControllerId;
        }
        controllerSizes = sizes;
        var selected = judged.FirstOrDefault(controller => controller.Id == SelectedControllerId);
        // #399: the status field covers the whole computer (lastReport), with one count, the same as the tree's header.
        // The selected controller only decides which ports are open.
        OnPropertyChanged(nameof(SelectedControllerId));
        OnPropertyChanged(nameof(StatusScope));
        UpdateBusCounts(judged, ComputerHubsFunc(judged));

        var placement = MonitorPlacement.Place(judged, monitors ?? []);
        log.DisplayLinks(placement, judged);
        // #370: the tree is shown by the computer's ports, both halves of a connector together.
        var layout = history.Routers.Apply(PortTree.Build(judged, ports.Pairs, missing), missing);
        otherHalves = layout.OtherHalves;
        // #371: where the selected philosophy's limits fall, with this computer's measured counts, else the first ticked system's.
        // Every ticked system has its own count, so a row is at or over its limit when any of them says so, not only the first
        // one ticked: the order of the ticks never decides the warning. Of one limit the system with the highest count speaks.
        // A measured computer is one more system beside the ticked ones, as in the verdict; a ticked system that is this
        // computer is it, so it is not counted a second time with database values.
        List<IReadOnlyDictionary<string, IReadOnlyList<LimitMark>>> marked =
        [
            .. thisComputer != null ? [LimitMarks.Of(judged, Guide, thisComputer, measured: true, marks)] : Array.Empty<IReadOnlyDictionary<string, IReadOnlyList<LimitMark>>>(),
            // A simulated laptop is marked on the tree with its built-in hubs, as it is judged.
            .. options.Where(option => option.Laptop != null || thisComputer == null
                    || option.Profile.Platform != thisComputer.Platform || option.Profile.Chip != thisComputer.Chip)
                .Select(option => LimitMarks.Of(option.Laptop?.Apply(judged) ?? judged, Guide, option.Profile, measured: option.Laptop != null, marks)),
        ];
        IReadOnlyDictionary<string, IReadOnlyList<LimitMark>> limits = marked.Count == 0
            ? LimitMarks.Of(judged, Guide, null, measured: false, marks)
            : marked.SelectMany(each => each).GroupBy(each => each.Key)
                .ToDictionary(group => group.Key, group => (IReadOnlyList<LimitMark>)[.. group.SelectMany(each => each.Value)
                    .GroupBy(mark => (mark.Measure, mark.Level, mark.Bus, Devices: string.Join('+', mark.Devices)))
                    .Select(same => same.MaxBy(mark => mark.Count)!)]);
        if (Roots.Count == 0)
        {
            Roots.Add(NodeViewModel.Host(HostLine(judged), judged, layout, lines, marks, Mark, ResetMarks, placement, limits, Guide, TierLimitsFor, ComputerHubsFunc(judged)));
        }
        else
        {
            Roots[0].UpdateHost(HostLine(judged), judged, layout, lines, marks, placement, limits, Guide, TierLimitsFor, ComputerHubsFunc(judged));
        }
        var simulated = options.Count(option => option.Laptop != null);
        HasTierBars = Flat(Roots[0]).Any(row => row.BarTier != null);
        // The number is what the rows show, so the HOST line can never disagree with them; collapsed rows count too.
        var added = Flat(Roots[0]).Max(row => row.BarWithComputer - row.Tier) ?? 0;
        var mode = HostModeText(simulated, MeasuringComputer, OperatingSystems.Any(option => option.IsChecked), added,
            MeasuringComputer ? MeasuredHubs(judged) : 0);
        Roots[0].SetHostMode(
            IsViewing ? string.Format(CultureInfo.CurrentCulture, Strings.HostModeFile, ViewingText) : mode,
            simulated > 0,
            simulated == 0 && !MeasuringComputer ? AddsTip(Checked.Select(option => (option.ChipLabel, ChipHubs(option.Profile)))) : null,
            // Without this computer the PDF and the text tree name no computer, a viewed file's neither.
            MeasuringComputer ? null : mode);
        foreach (var row in Flat(Roots[0]).Where(row => row.KindSymbol != null && row.DeviceKind != UsbDeviceKind.Neither))
        {
            row.KindLimits = KindLimits(row.DeviceKind, row.Audio);
        }
        // Owner decisions in #142 and #208: while following, only the selected controller is open, and only when it has
        // devices, connected or disconnected. Once the user opens or closes a controller, their choices are kept.
        if (following)
        {
            // #370: the rows are ports now; the selected controller's ports are open.
            var open = selected != null && sizes[selected.Id] > 0 ? selected.Id : null;
            laying = true;
            foreach (var group in Roots[0].Children.Where(item => item.CanExpand))
            {
                // What cannot be placed stays open: it would be missed when closed.
                group.IsExpanded = group.Id == PortTree.OtherId || (open != null && group.GroupControllerIds.Contains(open));
            }
            laying = false;
        }
        watched.IntersectWith(Roots[0].Children); // Rows by port come and go with what is plugged in.
        foreach (var controller in Roots[0].Children.Where(item => item.Id != NodeViewModel.DisplaysId && watched.Add(item)))
        {
            controller.PropertyChanged += (sender, e) =>
            {
                if (!laying && e.PropertyName == nameof(NodeViewModel.IsExpanded) && sender is NodeViewModel { CanExpand: true })
                {
                    following = false;
                }
            };
        }
        StatusRows.Clear();
        // The profiles judge the hubs of the whole computer.
        var hubs = NodeViewModel.Count(judged, marks) is { } counted
            ? counted.AtLeast
                ? string.Format(CultureInfo.CurrentCulture, Strings.ReportAtLeast, NodeViewModel.HubsNumbers(counted))
                : NodeViewModel.HubsNumbers(counted)
            : null;
        // #368: this computer, unless left out (#621), judged with what it measures; the ticked systems below use database values.
        ThisComputerRow = lastReport.ThisComputer is { } here
            ? new StatusRow(ShortThisComputerLabel,
                StatusColors.Word(StatusLabels.Of(here.Report)), StatusColors.Hex(here.Report.Overall), ExceededLines(here.Report, hubs))
            : null;
        OnPropertyChanged(nameof(ThisComputerRow));
        OnPropertyChanged(nameof(ThisComputerRows));
        for (var i = 0; i < options.Count; i++)
        {
            var result = lastReport.Profiles[i].Report;
            StatusRows.Add(new StatusRow(options[i].ShortLabel, StatusColors.Word(StatusLabels.Of(result)), StatusColors.Hex(result.Overall), ExceededLines(result, hubs)));
        }
        OnPropertyChanged(nameof(NothingChecked));

        // #369: every system in exactly one group, by its whole set of findings; the log and the report get the whole
        // computer's groups, and so does the panel (#399).
        BuildOutcomeRows(options);
        OnPropertyChanged(nameof(OverallText));
        OnPropertyChanged(nameof(OverallWord));
        OnPropertyChanged(nameof(OverallSentence));
        OnPropertyChanged(nameof(OverallRank));
        OnPropertyChanged(nameof(OverallColor));
        // The strip (#473): the worst rating of the systems in the results, a reconnect as a measured problem, and what is
        // plugged into the computer's own ports.
        var rating = (lastReport.ThisComputer is { } rated ? [rated.Report] : Array.Empty<DiagnosticReport>())
            .Concat(lastReport.Profiles.Select(profile => profile.Report))
            .Select(report => OutcomeGroups.KindOf(SystemOutcome.From("", report)))
            .DefaultIfEmpty(OutcomeKind.Unknown).Min();
        Aliveness.Rated(rating, reconnected.Count > 0, AlivenessTrace.ExternalCount(judged));
        var uncovered = OperatingSystems.Where(option => option.IsChecked && !option.IsCovered).Select(option => option.ShortLabel).ToList();
        UncoveredText = uncovered.Count == 0 || guide == null ? ""
            : string.Format(CultureInfo.CurrentCulture, Strings.UncoveredSystems, guide.Name, string.Join(", ", uncovered));
        OnPropertyChanged(nameof(UncoveredText));
        OnPropertyChanged(nameof(HasUncovered));
        // The tree's rows: what is not known about each hub or device, in its hover (#397); what is not known about the
        // computer itself, in the computer's row (#406).
        var unknownBySubject = (lastReport.ThisComputer is { } measuredHere ? measuredHere.Report.Findings : [])
            .Concat(lastReport.Profiles.SelectMany(result => result.Report.Findings))
            .Where(finding => finding.Kind == FactKind.Unknown)
            .GroupBy(finding => finding.SubjectId == DiagnosticEvaluator.ComputerId ? NodeViewModel.HostId : finding.SubjectId)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<string>)[.. group.Select(finding => finding.Brief).Distinct()]);
        foreach (var row in Flat(Roots[0]))
        {
            row.Unknowns = unknownBySubject.GetValueOrDefault(row.Id) ?? [];
        }
        log.Outcomes(OutcomeGroups.Lines(OutcomeGroups.Group(Systems(all, options))));

        Disconnected.Clear();
        foreach (var device in all.Counts.Missing)
        {
            Disconnected.Add(DisconnectedItem(Strings.DisconnectedFrom, device) with { Missing = true });
        }
        foreach (var device in reconnected)
        {
            Disconnected.Add(DisconnectedItem(Strings.ReconnectedOn, device));
        }
        changedConnections.Clear();
        changedConnections.UnionWith(Disconnected.Select(item => item.SubjectId));
        Findings.Clear();
        if (options.Count == 0)
        {
            foreach (var finding in lastReport.Counts.Findings.Where(finding => finding.IsReal).Concat(portFindings))
            {
                Findings.Add(Item(FindingHeader(finding), finding));
            }
            BuildProblems();
            return;
        }
        // Owner decision in #68 (rule in #72): only the strictest checked profile's findings are listed, named after it
        // when several are checked. Detected facts (errors, disconnections) are listed once, unnamed, whichever profile reports them.
        // Owner decision in #85: only real findings are listed; unknowns and database facts are in the log only.
        // #468: a system the guide does not define is never the strictest; its findings are only its note.
        var defined = Enumerable.Range(0, profiles.Count).Where(i => !lastReport.Profiles[i].Report.NotDefined).ToList();
        var strictest = defined.Count == 0 ? 0 : defined[StrictestProfile.Of([.. defined.Select(i => profiles[i])], Guide)];
        var findings = lastReport.Profiles[strictest].Report.Findings
            .Concat(lastReport.Profiles.SelectMany(result => result.Report.Findings).Where(finding => finding.Kind == FactKind.DetectedFact))
            .Where(finding => finding.IsReal)
            .Concat(portFindings)
            .Distinct();
        // This computer's own findings that no listed one already says, so the list explains its "Over limit" rows too.
        var said = findings.Select(finding => (finding.Kind, finding.SubjectId, finding.Message)).ToHashSet();
        var mine = (lastReport.ThisComputer?.Report.Findings ?? [])
            .Where(finding => finding.IsReal && finding.Kind != FactKind.DetectedFact && !said.Contains((finding.Kind, finding.SubjectId, finding.Message)))
            .ToList();
        string Named(string system, Finding finding) =>
            string.Format(CultureInfo.CurrentCulture, Strings.FindingHeaderForProfile, system, KindText(finding.Kind), finding.SubjectName);
        foreach (var finding in findings)
        {
            Findings.Add(Item(finding.Kind == FactKind.DetectedFact || (options.Count == 1 && mine.Count == 0)
                ? FindingHeader(finding)
                : Named(options[strictest].ShortLabel, finding), finding));
        }
        foreach (var finding in mine)
        {
            Findings.Add(Item(Named(ShortThisComputerLabel, finding), finding));
        }
        BuildProblems();
    }

    private FindingItem Item(string header, Finding finding) => new(header, finding.Brief)
    {
        UnderRow = UnderRow(finding),
        SubjectId = finding.SubjectId,
        Detected = finding.Kind == FactKind.DetectedFact,
        SubjectName = finding.SubjectName,
    };

    // A display without MST is said under its row in other words, so it is matched by its display alone.
    private bool UnderRow(Finding finding) => finding.Kind == FactKind.PredictedRisk
        && (underRows.Contains((finding.SubjectId, finding.Brief))
            || finding.Brief.StartsWith("⚠ No MST", StringComparison.Ordinal) && underRows.Contains((finding.SubjectId, string.Format(CultureInfo.CurrentCulture, Strings.OutcomeNoMstIssue, finding.SubjectName))));

    private DisconnectedItem DisconnectedItem(string format, MissingDevice device)
    {
        var id = device.Node.Id;
        // A reconnect with its time (#543).
        var text = string.Format(CultureInfo.CurrentCulture, format, device.Node.Name, device.PortName, device.At?.ToString("t", CultureInfo.CurrentCulture));
        return new DisconnectedItem(
            text,
            new RelayCommand(() =>
            {
                history.Clear(id);
                Refresh();
                Tests.Av.DisconnectedCleared(text, Disconnected.Count);
            }))
        {
            SubjectId = id,
        };
    }

    // Every report behind the one verdict: the ticked systems' and, when measured, this computer's.
    private static IEnumerable<DiagnosticReport> Judging(SystemsReport all) =>
        all.Profiles.Concat(all.ThisComputer is { } here ? [here] : []).Select(result => result.Report);

    private static string FindingHeader(Finding finding) =>
        string.Format(CultureInfo.CurrentCulture, Strings.FindingHeader, KindText(finding.Kind), finding.SubjectName);

    // Owner decision in #263: the status field lists only what is exceeded; within and unknown are in the log only.
    // #298: the hubs as everywhere, "External hubs: 3 (2+1), limit 1 on USB 2 (exceeded)": the limit is judged per bus.
    private static IReadOnlyList<string> ExceededLines(DiagnosticReport result, string? hubs)
    {
        var checks = new (string Label, LimitState? State, long? Actual, long? Limit)[]
        {
            (Strings.LimitHubs, result.Hubs.State, result.Hubs.Actual, result.Hubs.Limit),
            (Strings.LimitTiers, result.Tiers.State, result.Tiers.Actual, result.Tiers.Limit),
            (Strings.LimitChain, result.Chain.State, result.Chain.Actual, result.Chain.Limit),
            (Strings.LimitDisplays, result.Displays.State, result.Displays.ExternalDisplays, result.Displays.MaxExternal),
        };
        string Line((string Label, LimitState? State, long? Actual, long? Limit) check) =>
            check.Label != Strings.LimitHubs || hubs == null
                ? string.Format(CultureInfo.CurrentCulture, Strings.LimitLine, check.Label, check.Actual, check.Limit, Strings.LimitExceeded)
                : result.HubsBus is { } bus
                ? string.Format(CultureInfo.CurrentCulture, Strings.LimitLineOnBus, check.Label, hubs, check.Limit,
                    bus == UsbBus.Usb2 ? Strings.CountsBusUsb2 : Strings.CountsBusUsb3, Strings.LimitExceeded)
                : string.Format(CultureInfo.CurrentCulture, Strings.LimitLine, check.Label, hubs, check.Limit, Strings.LimitExceeded);
        IEnumerable<string> lines = [.. checks.Where(check => check.State == LimitState.Exceeded).Select(Line)];
        // #296: a warning on the profile, whatever its result word.
        return result.NoMst ? [.. lines, Strings.NoMstWarning] : [.. lines];
    }

    private static string KindText(FactKind kind) => kind switch
    {
        FactKind.DetectedFact => Strings.KindDetectedFact,
        FactKind.VerifiedDatabaseFact => Strings.KindVerifiedDatabaseFact,
        FactKind.PredictedRisk => Strings.KindPredictedRisk,
        _ => Strings.KindUnknown,
    };
}
