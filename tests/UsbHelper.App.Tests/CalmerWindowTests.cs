using UsbHelper.App.ViewModels;
using UsbHelper.Core.Database;
using UsbHelper.Core.Detection;

namespace UsbHelper.App.Tests;

/// <summary>
/// A calmer window (#397, #399, #406): the result in one line per group ("Not within limits on:", "No MST on:", "Within limits on:"
/// and a quiet line for the systems not fully known), each system once; unknowns in the rows' hover.
/// </summary>
public class CalmerWindowTests
{
    private static UsbNode Port(string hub, int number, UsbNode child) =>
        new($"{hub}|port{number}", UsbNodeKind.Port, $"Port {number}", [child]) { PortNumber = number };

    private static UsbNode Hub(string id, UsbNode child, bool? local = false) =>
        new(id, UsbNodeKind.Hub, id, [Port(id, 1, child)]) { InLocalMachine = local };

    // Three hubs outside the computer on its own port, a keyboard behind them, and two DisplayPort monitors. This computer
    // (Windows Intel) measures 0 hubs of its own: 5 tiers. Apple silicon has 1: 6 tiers, over USB-Helper's recommended 5.
    // Linux has no MST, so one monitor is duplicated; the others do not know their displays' maximum.
    private static UsbNode Controller(string id, UsbNode root) => new(id, UsbNodeKind.Controller, id, [root]);

    private static readonly IReadOnlyList<UsbNode> Desk =
        [Controller("C1", Hub("ROOT", Hub("HUB1", Hub("HUB2", Hub("HUB3", new UsbNode("KEYBOARD", UsbNodeKind.Device, "KEYBOARD", []) { InLocalMachine = false }))), local: null))];

    private static readonly IReadOnlyList<DisplayMonitor> Monitors =
        [new("M1", "Monitor 1", MonitorOutput.DisplayPort), new("M2", "Monitor 2", MonitorOutput.DisplayPort)];

    private static MainViewModel Window(IReadOnlyList<UsbNode>? tree = null)
    {
        var window = new MainViewModel(DatabaseFormats.Read(4, EmbeddedDatabase.Files()[4]), [], new ComputerIdentity("", "", Platform: "windows-intel"), () => Monitors);
        window.IncludeThisComputer = true; // Off at every start.
        foreach (var option in window.OperatingSystems)
        {
            option.IsChecked = option.Profile.Id is "windows-intel" or "macos-apple-silicon" or "windows-amd" || option.Profile.Id == LinuxIntel;
        }
        window.Load(tree ?? Desk);
        return window;
    }

    // Linux once the database has it (#516); Ubuntu before. Drop the fallback when #554 is on the database branch.
    private static readonly string LinuxIntel = EmbeddedDatabase.Files()[4].ContainsKey("platforms/linux.yaml") ? "linux-intel" : "ubuntu-intel";

    private static string Label(MainViewModel window, string id) => window.OperatingSystems.Single(option => option.Profile.Id == id).ShortLabel;

    private static IEnumerable<NodeViewModel> Flat(NodeViewModel item) => item.Children.SelectMany(Flat).Prepend(item);

    // #524: a device's link speed stands beside its name; it changes no count.
    [Fact]
    public void ADeviceShowsItsLinkSpeed()
    {
        var keyboard = new UsbNode("KEYBOARD", UsbNodeKind.Device, "KEYBOARD", []) { InLocalMachine = false, LinkSpeed = UsbLinkSpeed.Low };
        IReadOnlyList<UsbNode> tree = [Controller("C1", Hub("ROOT", Hub("HUB1", Hub("HUB2", Hub("HUB3", keyboard))), local: null))];

        var text = TreeText.Render(Window(tree).Roots[0]);

        Assert.Contains("KEYBOARD (1.5 Mbps)", text, StringComparison.Ordinal);
        Assert.Equal(Window().StatusRows.Select(row => row.Word), Window(tree).StatusRows.Select(row => row.Word));
    }

    // On the connected Mac the line uses the measured tier limit, as the count does, not the chip file (#522).
    [Fact]
    public void TheComputersLineUsesTheMeasuredTierLimit()
    {
        var window = new MainViewModel(DatabaseFormats.Read(4, EmbeddedDatabase.Files()[4]), [], new ComputerIdentity("", "", Platform: "macos-apple-silicon"), () => Monitors);
        window.IncludeThisComputer = true; // Off at every start.
        window.Load([Desk[0] with { TierLimit = 6 }]);

        Assert.Contains("built-in hubs: 1 (measured: tier limit 6)", window.Roots[0].Text, StringComparison.Ordinal);
    }

    // Owner 2026-12-21: measuring this computer never moves the real tree. The rows keep their tier; the computer's own hubs
    // are added to the text as "3+1" and drawn as the dotted bar.
    [Fact]
    public void MeasuringTheComputerKeepsTheTierAndAddsItsHubsAsPlusN()
    {
        var window = new MainViewModel(DatabaseFormats.Read(4, EmbeddedDatabase.Files()[4]), [], new ComputerIdentity("", "", Platform: "macos-apple-silicon"), () => Monitors);
        window.Load([Desk[0] with { TierLimit = 6 }]);
        var raw = Flat(window.Roots[0]).Where(row => row.Tier != null).ToDictionary(row => row.Id, row => (row.Tier, row.TierText));
        Assert.NotEmpty(raw);

        var rawDeepest = raw.Values.Max(row => row.Tier);
        window.IncludeThisComputer = true; // Off at every start.
        var measured = Flat(window.Roots[0]).Where(row => row.Tier != null).ToList();

        Assert.Equal(raw.Keys.Order(), measured.Select(row => row.Id).Order());
        Assert.All(measured, row => Assert.Equal(raw[row.Id].Tier, row.Tier));
        Assert.All(measured, row => Assert.Equal(row.Tier + 1, row.BarWithComputer));
        Assert.All(measured, row => Assert.Contains($"Tier {row.Tier}+1", row.TierText, StringComparison.Ordinal));
        Assert.Equal("HOST - This computer + OS Systems +1 Tier reported", window.Roots[0].RowText);
        // The HOST summary, the port lines and the panel's table say the deepest tier as the rows do.
        var counted = Flat(window.Roots[0]).Where(row => row.Counts != null).ToList();
        Assert.True(counted.Count > 1);
        Assert.All(counted, row => Assert.Contains("+1", row.CountsTail, StringComparison.Ordinal));
        Assert.EndsWith($", deepest tier: {rawDeepest}+1", window.Roots[0].Counts, StringComparison.Ordinal);
        Assert.Contains(window.BusCountsRows, row => row.DeepestTier == $"{rawDeepest}+1");
    }

    // Owner 2026-12-28: a measured computer with no hubs of its own, or with none it can read, never takes the ticked
    // systems' own "+1" away, and the HOST line does not call their hubs "reported".
    [Theory]
    [InlineData("windows-intel", 7)] // Measured: none (a virtual machine, a PC without a built-in hub).
    [InlineData("linux-arm", null)] // Not reported.
    public void MeasuringTheComputerKeepsTheTickedSystemsHubs(string platform, int? tierLimit)
    {
        var files = EmbeddedDatabase.Files();
        var database = DatabaseFormats.Read(files.Keys.Max(), files[files.Keys.Max()]);
        var window = new MainViewModel(database, [], new ComputerIdentity("", "", Platform: platform), () => Monitors);
        foreach (var option in window.OperatingSystems)
        {
            option.IsChecked = option.Profile.Id == "macos-apple-silicon";
        }
        window.Load([Desk[0] with { TierLimit = tierLimit }]);
        var ticked = Flat(window.Roots[0]).Where(row => row.Tier != null).ToDictionary(row => row.Id, row => row.TierText);
        Assert.All(ticked.Values, text => Assert.Contains("+1", text, StringComparison.Ordinal));

        window.IncludeThisComputer = true;
        var measured = Flat(window.Roots[0]).Where(row => row.Tier != null).ToList();

        Assert.All(measured, row => Assert.Equal(ticked[row.Id], row.TierText));
        Assert.Contains("+1", window.Roots[0].CountsTail, StringComparison.Ordinal);
        Assert.Equal("HOST - This computer + OS Systems +1 Tier", window.Roots[0].RowText);
    }

    // Owner 2026-12-28: "This computer" is one more system beside the ticked ones. Ticking it hides none of them, on the
    // HOST line or in the results.
    [Fact]
    public void ThisComputerIsNamedTogetherWithTheTickedSystems()
    {
        var files = EmbeddedDatabase.Files();
        var database = DatabaseFormats.Read(files.Keys.Max(), files[files.Keys.Max()]);
        var window = new MainViewModel(database, [], new ComputerIdentity("", "", Platform: "windows-intel"), () => Monitors);
        foreach (var option in window.OperatingSystems)
        {
            option.IsChecked = option.Profile.Id is "macos-apple-silicon" or "windows-arm";
        }
        window.Load(Desk);
        var ticked = window.OperatingSystems.Where(option => option.IsChecked).ToList();

        window.IncludeThisComputer = true;

        Assert.Equal(ticked, window.OperatingSystems.Where(option => option.IsChecked));
        Assert.StartsWith("HOST - This computer + OS Systems", window.Roots[0].RowText, StringComparison.Ordinal);
        var named = string.Join(' ', window.OutcomeRows.SelectMany(row => row.Systems));
        Assert.All(ticked, option => Assert.Contains(option.ShortLabel, named, StringComparison.Ordinal));
        Assert.Contains(window.ThisComputerRow!.Label, named, StringComparison.Ordinal);
    }

    // Controllers that measure different hidden hubs: no single number holds for every tier, so none is named.
    [Fact]
    public void ControllersThatDisagreeNameNoHiddenHubs()
    {
        var window = new MainViewModel(DatabaseFormats.Read(4, EmbeddedDatabase.Files()[4]), [], new ComputerIdentity("", "", Platform: "macos-apple-silicon"), () => Monitors);
        window.IncludeThisComputer = true; // Off at every start.
        window.Load([Desk[0] with { TierLimit = 6 }, Controller("C2", Hub("ROOT2", new UsbNode("D2", UsbNodeKind.Device, "D2", []), local: null)) with { TierLimit = 7 }]);

        Assert.Equal(window.HostName, window.Roots[0].Text);
    }

    // Owner 2026-12-26: the closed status rail says the same words as the open one, capital included.
    [Fact]
    public void TheClosedStatusWordsStartTheOpenSentence()
    {
        var window = Window();

        Assert.True(char.IsUpper(window.OverallWord[0]));
        Assert.StartsWith(window.OverallWord, window.OverallSentence, StringComparison.Ordinal);
    }

    // Without a measured tier limit nothing is named, also where the chip file has a value: files are for ticked systems.
    [Theory]
    [InlineData("macos-apple-silicon")]
    [InlineData("windows-intel")]
    public void WithoutAMeasurementTheComputersLineIsItsName(string platform)
    {
        var window = new MainViewModel(DatabaseFormats.Read(4, EmbeddedDatabase.Files()[4]), [], new ComputerIdentity("", "", Platform: platform), () => Monitors);
        window.IncludeThisComputer = true; // Off at every start.
        window.Load(Desk);

        Assert.Equal(window.HostName, window.Roots[0].Text);
    }

    // Owner 2026-12-17: laptops and machines with known issues are one list, any number ticked, each its own result line.
    [Fact]
    public void EachTickedLaptopIsItsOwnResultLine()
    {
        var window = Window();
        var before = window.StatusRows.Count;
        var laptops = window.Computers.Where(option => option.Laptop != null).ToList();
        Assert.True(laptops.Count >= 2);

        laptops[0].IsChecked = true;
        laptops[1].IsChecked = true;

        Assert.Equal(before + 2, window.StatusRows.Count);
        Assert.Contains(window.StatusRows, row => row.Label == laptops[0].ShortLabel);
        Assert.Contains(window.StatusRows, row => row.Label == laptops[1].ShortLabel);
        // Off at every start, and a laptop never changes the tree itself.
        Assert.All(Window().Computers, option => Assert.False(option.IsChecked));
    }

    // #1475: one row per system, systems of one operating system with the same result together, worst first.
    [Fact]
    public void EachSystemIsOnOneRowWorstFirstAndSameResultsShareARow()
    {
        var window = Window();

        var systems = window.Sections[1];
        Assert.Equal("Systems", systems.Title);
        Assert.Equal(["Over limit", "No MST", ""], systems.Rows.Select(row => row.Word));
        Assert.Equal([Label(window, "macos-apple-silicon")], systems.Rows[0].Systems);
        Assert.Equal([Label(window, LinuxIntel)], systems.Rows[1].Systems);
        // An unknown display limit is not said (owner, 2026-12-15), so both Windows chips are within limits, on one row.
        Assert.Equal(("Windows", "AMD, Intel"), (systems.Rows[2].Name, systems.Rows[2].Detail));
        Assert.Empty(systems.Rows[2].Issues);
        Assert.False(window.Sections[2].HasRows);
    }

    // The duplicated display is said under each row it is true for, also one that is over a limit.
    [Fact]
    public void NoMstIsSaidUnderItsRows()
    {
        var window = Window();
        const string Said = "⚠ Monitor 2 is duplicated: use a second USB-C port or DisplayLink to extend it.";

        Assert.Equal(Said, Assert.Single(window.Sections[1].Rows[1].Issues).Text);
        Assert.Contains(window.Sections[1].Rows[0].Issues, issue => issue.Text == Said);
        Assert.DoesNotContain(window.SetupFindings, finding => finding.Message.Contains("MST", StringComparison.Ordinal));
    }

    // A device unplugged and back is a connection change, not a fault on any system.
    [Fact]
    public void AReconnectIsNoFaultOnAnyRow()
    {
        var window = Window();
        var before = window.OutcomeRows.Select(row => row.Word).ToList();
        IReadOnlyList<UsbNode> without = [Controller("C1", Hub("ROOT", new UsbNode("OTHER", UsbNodeKind.Device, "OTHER", []), local: null))];

        window.Load(without);
        window.Load(Desk);

        Assert.NotEmpty(window.Disconnected);
        Assert.Equal(before, window.OutcomeRows.Select(row => row.Word));
    }

    // One missing device alone still says it is missing.
    [Fact]
    public void ALoneMissingDeviceIsCalledMissing()
    {
        var mouse = new UsbNode("MOUSE", UsbNodeKind.Device, "MOUSE", []);
        var other = new UsbNode("OTHER", UsbNodeKind.Device, "OTHER", []);
        var window = Window([Controller("C1", Hub("ROOT", other, local: null)), Controller("C2", Hub("ROOT2", mouse, local: null))]);

        window.Load([Controller("C1", Hub("ROOT", other, local: null)), Controller("C2", Hub("ROOT2", other with { Id = "OTHER2" }, local: null))]);

        Assert.Contains(window.Problems, problem => problem.Title == UsbHelper.App.Resources.Strings.CauseMissing);
    }

    // #1477: each problem once, the worst first, naming who each reason is true for; a gone device keeps its Clear.
    [Fact]
    public void ProblemsAreSaidOnceWorstFirstWithWhoTheyAreTrueFor()
    {
        var keyboard = new UsbNode("KEYBOARD", UsbNodeKind.Device, "KEYBOARD", []) { InLocalMachine = false };
        var mouse = new UsbNode("MOUSE", UsbNodeKind.Device, "MOUSE", []);
        IReadOnlyList<UsbNode> With(params UsbNode[] extra) =>
            [Controller("C1", Hub("ROOT", Hub("HUB1", Hub("HUB2", Hub("HUB3", Hub("HUB4", Hub("HUB5", keyboard))))), local: null)), .. extra];
        var window = Window(With(Controller("C2", Hub("ROOT2", mouse, local: null))));

        window.Load(With(Controller("C2", Hub("ROOT2", new UsbNode("OTHER", UsbNodeKind.Device, "OTHER", []), local: null))));
        window.ToggleProblems.Execute(null);

        Assert.Equal(0, window.Problems[0].Rank);
        Assert.True(window.Problems[0].Lines[0].CanClear);
        Assert.Equal(window.Problems.Select(problem => problem.Rank).Order(), window.Problems.Select(problem => problem.Rank));
        var deep = Assert.Single(window.Problems, problem => problem.Title == "KEYBOARD" || problem.Lines.Any(line => line.Shown.StartsWith("KEYBOARD: ", StringComparison.Ordinal)));
        Assert.All(deep.Lines, line => Assert.Contains(" · ", line.Shown, StringComparison.Ordinal));
        // Over the recommendation on 7 tiers holds for this computer and both Windows chips, not for macOS.
        Assert.Contains(deep.Lines, line => line.Shown.Contains("recommended", StringComparison.Ordinal) && line.Shown.Contains(" · All but ", StringComparison.Ordinal));
        // The gone mouse is one line with its Clear, not a finding as well.
        Assert.Single(window.Problems.SelectMany(problem => problem.Lines), line => line.Text.Contains("MOUSE", StringComparison.Ordinal));
    }

    // Devices with the same cause share an entry, each still named; only the first show until "Show all".
    [Fact]
    public void DevicesWithOneCauseShareAnEntryAndShowAllListsThemAll()
    {
        var devices = Enumerable.Range(1, 6).Select(i => new UsbNode($"D{i}", UsbNodeKind.Device, $"D{i}", []) { InLocalMachine = false }).ToArray();
        var hubs = devices.Select(device => Hub($"HUB-{device.Id}", Hub($"A-{device.Id}", Hub($"B-{device.Id}", Hub($"C-{device.Id}", Hub($"E-{device.Id}", device))))));
        var window = Window([.. hubs.Select((hub, i) => Controller($"C{i}", Hub($"ROOT{i}", hub, local: null)))]);

        Assert.True(window.HasMoreProblems);
        Assert.All(window.Problems, problem => Assert.True(problem.Lines.Count <= 4));
        window.ToggleProblems.Execute(null);

        var all = window.Problems.SelectMany(problem => problem.Lines).Select(line => line.Shown).ToList();
        Assert.All(devices, device => Assert.Contains(all, line => line.StartsWith($"{device.Name}: ", StringComparison.Ordinal)));
        Assert.Contains(window.Problems, problem => problem.Title.EndsWith(" devices", StringComparison.Ordinal));
    }

    // A device that failed on its port is one thing, not two devices.
    [Fact]
    public void AFaultOnADeviceAndItsPortIsSaidOnce()
    {
        var failed = new UsbNode("FAILED", UsbNodeKind.Device, "Unknown USB device", []) { Problem = "Not recognised." };
        var port = new UsbNode("P1", UsbNodeKind.Port, "Port 1", [failed]) { PortNumber = 1, Problem = "Not recognised." };
        var window = Window([Controller("C1", new UsbNode("ROOT", UsbNodeKind.Hub, "ROOT", [port]))]);

        var problem = Assert.Single(window.Problems, each => each.Rank == 1);
        Assert.Equal("Unknown USB device (Port 1 of ROOT)", problem.Title);
        Assert.Single(problem.Lines);
    }

    // One line per device and limit, the higher tier named for who has it; hubs with one name are numbered.
    [Fact]
    public void ADevicesTiersAreOneLineAndSameNamesAreNumbered()
    {
        var keyboard = new UsbNode("KEYBOARD", UsbNodeKind.Device, "KEYBOARD", []) { InLocalMachine = false };
        UsbNode Deep(string id) => Hub($"{id}1", Hub($"{id}2", Hub($"{id}3", Hub($"{id}4", Hub($"{id}5", keyboard with { Id = id, Name = "PAD" })))));
        var window = Window([Controller("C1", Hub("ROOT", Deep("A"), local: null)), Controller("C2", Hub("ROOT2", Deep("B"), local: null))]);
        window.ToggleProblems.Execute(null);

        var lines = window.Problems.SelectMany(problem => problem.Lines.Select(line => $"{problem.Title} | {line.Shown}")).ToList();
        Assert.Contains(lines, line => line.Contains("PAD #1", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains("PAD #2", StringComparison.Ordinal));
        Assert.Contains(lines, line => line.Contains(", or ", StringComparison.Ordinal) && line.Contains("(recommended limit ", StringComparison.Ordinal));
    }

    // Five hubs: Apple silicon is on tier 8, over USB-Helper's max 7; this computer on tier 7, over its recommended 5.
    // Each in its group with its own reason, and the status box counts them.
    [Fact]
    public void ThisComputerAndTheSystemsHaveTheirOwnGroups()
    {
        var keyboard = new UsbNode("KEYBOARD", UsbNodeKind.Device, "KEYBOARD", []) { InLocalMachine = false };
        var window = Window([Controller("C1", Hub("ROOT", Hub("HUB1", Hub("HUB2", Hub("HUB3", Hub("HUB4", Hub("HUB5", keyboard))))), local: null))]);

        var here = Assert.Single(window.Sections[0].Rows);
        Assert.Equal((window.ShortHostName, "Over limit"), (here.Name, here.Word));
        Assert.Contains(here.Issues, issue => issue.Text.Contains("recommended limit", StringComparison.Ordinal));
        var mac = window.Sections[1].Rows[0];
        Assert.Equal(StatusColors.Hex(Core.Diagnostics.ConnectionStatus.Purple), mac.Color);
        Assert.Contains(mac.Issues, issue => issue.Text.Contains(", limit ", StringComparison.Ordinal));
        var over = window.OutcomeRows.Where(row => row.Word == "Over limit").Sum(row => row.Systems.Count);
        Assert.Equal($"Over limit on {over} of {window.OutcomeRows.Sum(row => row.Systems.Count)}", window.OverallSentence);
        Assert.Equal("Over limit", window.OverallWord);
        // What a row says is not said again under Findings.
        Assert.All(window.SetupFindings, finding => Assert.DoesNotContain(window.OutcomeRows.SelectMany(row => row.Issues), issue => issue.Text == finding.Message));
    }

    // The philosophy's details are built once per guide, and again when another guide is picked (#406).
    [Fact]
    public void ThePhilosophysDetailsFollowThePickedGuide()
    {
        var window = Window();
        var before = window.GuideInfo;
        Assert.Same(before, window.GuideInfo);

        window.Guides.Single(option => option.Guide?.Id == "ochno").IsSelected = true;

        Assert.NotSame(before, window.GuideInfo);
        Assert.StartsWith(GuideLine.For(window.Guide!), window.GuideInfo!.Summary, StringComparison.Ordinal);
    }

    // #406: clicking a reason selects its device, which builds the results again; the count stays shown.
    [Fact]
    public void ClickingAReasonKeepsWhatWasCountedShown()
    {
        var window = Window();
        var issue = window.Sections[1].Rows[0].Issues.First(each => each.Counted != null);
        Assert.False(issue.ShowsCounted);

        issue.IsOpen = true;
        window.SelectDevice(issue.SubjectId);

        Assert.True(window.Sections[1].Rows[0].Issues.Single(each => each.Key == issue.Key).ShowsCounted);
    }

    // What is not known about one hub is in its row's hover; about the computer itself, in the computer's row (#406);
    // on every controller, not only the selected one (#399).
    [Fact]
    public void UnknownsAreInTheRowsHoverOnEveryController()
    {
        // C2: a hub on a port the system says nothing about.
        var other = Controller("C2", Hub("ROOT2", Hub("LOOSE", new UsbNode("MOUSE", UsbNodeKind.Device, "MOUSE", []), local: null), local: null));
        var window = Window([.. Desk, other]);
        window.SelectedNode = Flat(window.Roots[0]).First(row => row.Id == "KEYBOARD");

        var loose = Flat(window.Roots[0]).First(row => row.Id == "LOOSE");
        Assert.NotEmpty(loose.Unknowns);
        Assert.Contains("Not known: ", loose.RowTip, StringComparison.Ordinal);
        Assert.DoesNotContain(window.OutcomeRows.SelectMany(row => row.Issues), issue => loose.Unknowns.Contains(issue.Text));
    }
}
