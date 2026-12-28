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
        var named = string.Join(' ', window.OutcomeRows.Select(row => row.Systems));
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
        Assert.StartsWith(window.OverallWord + ":", window.OverallSentence, StringComparison.Ordinal);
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

    [Fact]
    public void EachSystemIsOnOneLineWorstFirstAndTheQuietLineLast()
    {
        var window = Window();

        Assert.Equal(["Not within limits on:", "No MST on:", "Within limits on:"], window.OutcomeRows.Select(row => row.Title));
        Assert.Equal(Label(window, "macos-apple-silicon"), window.OutcomeRows[0].Systems); // Also no MST: the worse line only.
        Assert.Equal(Label(window, LinuxIntel), window.OutcomeRows[1].Systems);
        // An unknown display limit is not said (owner, 2026-12-15), so both Windows systems are within limits.
        Assert.Contains(Label(window, "windows-intel"), window.OutcomeRows[2].Systems, StringComparison.Ordinal);
        Assert.Contains(Label(window, "windows-amd"), window.OutcomeRows[2].Systems, StringComparison.Ordinal);
        Assert.False(window.OutcomeRows[2].IsQuiet);
        Assert.Equal("●", window.OutcomeRows[0].Mark);
    }

    // The duplicated display is said once, on its own line, never among the other issues.
    [Fact]
    public void NoMstIsItsOwnLineAndNotAnIssueOfTheOthers()
    {
        var window = Window();

        var noMst = Assert.Single(window.OutcomeRows, row => row.Title == "No MST on:");
        // Named by the display, never by a system: macOS lacks MST too, but it is on "Not within limits on:" only.
        Assert.Equal("⚠ Monitor 2 is duplicated: use a second USB-C port or DisplayLink to extend it.", Assert.Single(noMst.Issues).Text);
        Assert.DoesNotContain(window.OutcomeRows.Where(row => row != noMst).SelectMany(row => row.Issues),
            issue => issue.SubjectId == "M2" || issue.Text.Contains("MST", StringComparison.Ordinal));
    }

    // Five hubs: Apple silicon is on tier 8, over USB-Helper's max 7; this computer on tier 7, over its recommended 5.
    // Two different issues, one "Not within limits on:" line (#399), purple for the worst.
    [Fact]
    public void EverySystemThatIsNotStableIsOnOneLine()
    {
        var keyboard = new UsbNode("KEYBOARD", UsbNodeKind.Device, "KEYBOARD", []) { InLocalMachine = false };
        var window = Window([Controller("C1", Hub("ROOT", Hub("HUB1", Hub("HUB2", Hub("HUB3", Hub("HUB4", Hub("HUB5", keyboard))))), local: null))]);

        var line = Assert.Single(window.OutcomeRows, row => row.Title == "Not within limits on:");
        Assert.Contains(Label(window, "macos-apple-silicon"), line.Systems, StringComparison.Ordinal);
        Assert.Contains("measured", line.Systems, StringComparison.Ordinal);
        Assert.Equal(StatusColors.Hex(Core.Diagnostics.ConnectionStatus.Purple), line.Color);
        Assert.Equal(line.Issues.Count, line.Issues.Select(issue => issue.Key).Distinct().Count());
        Assert.Contains(line.Issues, issue => issue.Text.Contains(", limit ", StringComparison.Ordinal));
        Assert.Contains(line.Issues, issue => issue.Text.Contains("recommended limit", StringComparison.Ordinal));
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

    // #406: clicking an issue selects its device, which builds the results again; the line stays open and the count shows.
    [Fact]
    public void ClickingAnIssueKeepsItsLineOpenAndShowsWhatWasCounted()
    {
        var window = Window();
        window.OutcomeRows[0].Toggle.Execute(null);
        var issue = Assert.Single(window.OutcomeRows[0].Issues);
        Assert.False(issue.ShowsCounted);

        issue.IsOpen = true;
        window.SelectDevice(issue.SubjectId);

        Assert.True(window.OutcomeRows[0].IsExpanded);
        Assert.True(window.OutcomeRows[0].ShowsIssues);
        Assert.True(Assert.Single(window.OutcomeRows[0].Issues).ShowsCounted);
        Assert.True(window.OutcomeRows[0].IsExpanded);
    }

    [Fact]
    public void ARefreshKeepsTheOpenLines()
    {
        var window = Window();
        window.OutcomeRows[1].Toggle.Execute(null);

        window.Load(Desk);

        Assert.Equal([false, true, false], window.OutcomeRows.Select(row => row.IsExpanded));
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
