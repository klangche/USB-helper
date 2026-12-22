using UsbHelper.App.ViewModels;
using UsbHelper.Core.Detection;
using UsbHelper.Core.Diagnostics;
using UsbHelper.Core.Topology;

namespace UsbHelper.App.Tests;

// #134: the tree as text, as it is shown, for the log and the clipboard.
public class TreeTextTests
{
    private static UsbNode Device(string id) => new(id, UsbNodeKind.Device, id, []);

    private static UsbNode Port(string hubId, int number, UsbNode? child) =>
        new($"{hubId}|port{number}", UsbNodeKind.Port, $"Port {number}", child == null ? [] : [child]) { PortNumber = number };

    private static UsbNode Hub(string id, params UsbNode?[] ports) =>
        new(id, UsbNodeKind.Hub, id, ports.Select((child, index) => Port(id, index + 1, child)).ToList());

    // Controller > root hub (port 1, USB-C: hub with a keyboard and an empty port; port 2: DisplayLink adapter).
    private static IReadOnlyList<UsbNode> Desk()
    {
        var root = Hub("ROOT", Hub("HUB", Device("KEYBOARD") with { VendorId = 0x046D, ProductId = 0xC31C }, null),
            Device("DL") with { VendorId = UsbNode.DisplayLinkVendorId, ProductId = 0x6006 });
        root = root with { Children = [root.Children[0] with { UsbC = true }, root.Children[1]] };
        return [new UsbNode("C1", UsbNodeKind.Controller, "Controller", [root])];
    }

    private static IReadOnlyList<DisplayMonitor> Monitors() =>
        [new("PANEL", null, MonitorOutput.Internal), new("DELL", "DELL U2723QE", MonitorOutput.Hdmi)];

    private static MainViewModel Loaded(EventLog log, FakeWindow? window = null)
    {
        var viewModel = new MainViewModel(null, [], new ComputerIdentity("Dell Inc.", "Latitude 7450"), Monitors, log) { Window = window };
        viewModel.Load(Desk());
        return viewModel;
    }

    private static readonly string Golden = string.Join(Environment.NewLine,
        "Dell Inc. Latitude 7450 (Hubs: 3, devices: 2, deepest tier: 5)", // All controllers (#210).
        "|-- Port 1 [USB-C] (Hubs: 3, devices: 1, deepest tier: 5)", // #370: a row per port of the computer, with its own counts.
        "|   `-- [+2 Hub] HUB - not enough evidence", // No profile is checked, so every result is unknown. The marked line counts: +2 hubs, which are 2 tiers too (#307).
        "|       `-- Port 1",
        "|           `-- KEYBOARD (046D:C31C) - not enough evidence",
        "|-- Port 2 (Hubs: 0, devices: 1, deepest tier: 2)",
        "|   `-- [Display] DL (17E9:6006) - not enough evidence (Extended display: DisplayLink driver required)",
        "`-- Displays",
        "    |-- Monitor (built-in)",
        "    `-- DELL U2723QE (HDMI)");

    [Fact]
    public void TheTreeIsDrawnWithPlainTextLines()
    {
        var viewModel = Loaded(new EventLog());
        Find(viewModel.Roots[0], "HUB").Mark = CableMark.OfHubs(2);

        Assert.Equal(Golden, TreeText.Render(viewModel.Roots[0]));
    }

    // #298: with the buses known, the counts show the hubs on USB 2, USB 3 and USB 4 in brackets.
    [Fact]
    public void TheCountsShowTheHubsPerBus()
    {
        static UsbNode OnBus(UsbNode node, UsbBus bus) => node with
        {
            Bus = node.Kind == UsbNodeKind.Port ? bus : null,
            Children = [.. node.Children.Select(child => OnBus(child, bus))],
        };
        var root = Hub("ROOT", Hub("HUB-USB2", Device("KEYBOARD")), Hub("HUB-USB3", Device("DISK")));
        root = root with { Children = [OnBus(root.Children[0], UsbBus.Usb2), OnBus(root.Children[1], UsbBus.Usb3)] };
        var viewModel = new MainViewModel(null, [], new ComputerIdentity("Dell Inc.", "Latitude 7450"), Monitors, new EventLog());
        viewModel.Load([new UsbNode("C1", UsbNodeKind.Controller, "Controller", [root])]);

        var lines = TreeText.Render(viewModel.Roots[0]).Split(Environment.NewLine);

        Assert.Equal("Dell Inc. Latitude 7450 (Hubs: 2 (1+1), devices: 2, deepest tier: 3)", lines[0]);
        Assert.Equal("|-- Port 1 (Hubs: 1 (1+0), devices: 1, deepest tier: 3)", lines[1]); // #370: each port has its own counts.
        Assert.Equal("|   `-- HUB-USB2 (USB 2) - not enough evidence", lines[2]); // With the bus of its port.
    }

    // #230: a header names the company, the room and the licensed email when any is set.
    [Fact]
    public void AHeaderNamesTheCompanyRoomAndLicensedEmail()
    {
        var viewModel = Loaded(new EventLog());
        Find(viewModel.Roots[0], "HUB").Mark = CableMark.OfHubs(2);

        Assert.Equal(string.Join(Environment.NewLine, "Company: Acme AB", "Room: Room 4.12", "Licensed to: test@example.com", "", Golden),
            TreeText.Render(viewModel.Roots[0], "Acme AB", "Room 4.12", "test@example.com"));
        Assert.Equal(string.Join(Environment.NewLine, "Room: Room 4.12", "", Golden), TreeText.Render(viewModel.Roots[0], null, "Room 4.12", null));
    }

    [Fact]
    public void WithoutCompanyRoomOrEmailThereIsNoHeader()
    {
        var viewModel = Loaded(new EventLog());
        Find(viewModel.Roots[0], "HUB").Mark = CableMark.OfHubs(2);

        Assert.Equal(Golden, TreeText.Render(viewModel.Roots[0], null, null, null));
    }

    [Fact]
    public void TheFirstReadAndEveryChangeLogTheTree()
    {
        var log = new EventLog();
        var viewModel = Loaded(log);

        Assert.Single(TreeEntries(log));

        viewModel.Apply([new UsbChange(UsbChangeKind.Removed, "ROOT", Port("ROOT", 2, null))]);

        var trees = TreeEntries(log);
        Assert.Equal(2, trees.Count);
        Assert.Contains("`-- DL (17E9:6006) (disconnected) - missing", trees[1]);
        Assert.Contains(trees[1], log.Export());
    }

    [Fact]
    public void ADisplayChangeLogsTheTreeOnlyWhenItLooksDifferent()
    {
        var log = new EventLog();
        IReadOnlyList<DisplayMonitor> monitors = Monitors();
        var viewModel = new MainViewModel(null, [], new ComputerIdentity(null, null), () => monitors, log);
        viewModel.Load(Desk());

        viewModel.DisplaysChanged(); // For example the work area changed: nothing to see.

        Assert.Single(TreeEntries(log));

        monitors = [Monitors()[0]];
        viewModel.DisplaysChanged();

        Assert.Equal(2, TreeEntries(log).Count);
        Assert.DoesNotContain("DELL U2723QE", TreeEntries(log)[1]);
    }

    // A cable mark changes the tree but is no display change: the next display event logs no tree for it.
    [Fact]
    public void ADisplayEventLogsNoTreeForAnEarlierChange()
    {
        var log = new EventLog();
        var viewModel = Loaded(log);
        Find(viewModel.Roots[0], "HUB").Mark = CableMark.OfHubs(2);

        viewModel.DisplaysChanged();

        Assert.Single(TreeEntries(log));
    }

    [Fact]
    public void CopyTreeAsTextGivesTheSameText()
    {
        var log = new EventLog();
        var window = new FakeWindow();
        var viewModel = Loaded(log, window);

        Assert.True(viewModel.CopyTreeCommand.CanExecute(null));
        viewModel.CopyTreeCommand.Execute(null);

        // The tree, then the verdict (owner 2026-12-22).
        var copied = Assert.Single(window.Copied);
        Assert.StartsWith(TreeText.Render(viewModel.Roots[0]), copied);
        Assert.Contains(Environment.NewLine + "Summary" + Environment.NewLine, copied);
        Assert.Contains("Overall result: ", copied);
    }

    // Owner 2026-12-22: the text, the PDF and the window say the same. The text is built from the same rows and the same
    // report model as the PDF, so every row and every verdict line must match.
    [Fact]
    public void CopiedTextMatchesTheReportModelRowForRow()
    {
        var window = new FakeWindow();
        var viewModel = Loaded(new EventLog(), window);
        viewModel.CopyTreeCommand.Execute(null);
        var lines = Assert.Single(window.Copied).Split(Environment.NewLine);
        var model = viewModel.Report(DateTime.Now, null, null, viewModel.RunningVersion);

        var rows = model.Tree;
        Assert.Equal(TreeText.Render(viewModel.Roots[0]).Split(Environment.NewLine).Length, rows.Count);
        for (var i = 0; i < rows.Count; i++)
        {
            Assert.Contains(rows[i].Text, lines[i], StringComparison.Ordinal);
            if (rows[i].Status is { } status)
            {
                Assert.Contains(" - " + StatusColors.Word(status), lines[i], StringComparison.Ordinal);
            }
            foreach (var note in rows[i].Notes.Concat(rows[i].Limits))
            {
                Assert.Contains("(" + note + ")", lines[i], StringComparison.Ordinal);
            }
        }

        var verdict = string.Join(Environment.NewLine, lines[rows.Count..]);
        Assert.Contains(StatusColors.Word(model.Overall), verdict, StringComparison.OrdinalIgnoreCase);
        foreach (var profile in model.Profiles)
        {
            Assert.Contains(profile.Label + " - " + StatusColors.Word(profile.Overall), verdict, StringComparison.Ordinal);
            foreach (var check in profile.Checks)
            {
                Assert.Contains("  " + check.Name + ": ", verdict, StringComparison.Ordinal);
            }
        }
        foreach (var outcome in model.Outcomes)
        {
            Assert.Contains(outcome, verdict, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ThereIsNothingToCopyBeforeTheTreeIsRead()
    {
        var viewModel = new MainViewModel(new ComputerIdentity(null, null));

        Assert.False(viewModel.CopyTreeCommand.CanExecute(null));
    }

    private static List<string> TreeEntries(EventLog log) =>
        [.. log.Entries.Select(entry => entry.Text).Where(text => text.StartsWith("Tree:", StringComparison.Ordinal))];

    private static NodeViewModel Find(NodeViewModel item, string id) => FindOrNull(item, id)!;

    private static NodeViewModel? FindOrNull(NodeViewModel item, string id) =>
        item.Id == id ? item : item.Children.Select(child => FindOrNull(child, id)).FirstOrDefault(found => found != null);

    // Records what the window was asked to copy.
    private sealed class FakeWindow : IMainWindowActions
    {
        public List<string> Copied { get; } = [];

        public void CopyText(string text) => Copied.Add(text);

        public void ExportSetup() { }

        public void ConfirmRefresh() { }

        public void ExportLog() { }

        public void ShowSettings() { }

        public void ShowUnlock() { }

        public void ShowAbout() { }

        public void ShowCustomGuide(CustomGuideViewModel editor) { }

        public void Exit() { }
    }
}
