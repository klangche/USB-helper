using System.ComponentModel;
using System.Globalization;
using SkiaSharp;
using UsbHelper.App.Licensing;
using UsbHelper.App.Resources;
using UsbHelper.App.Settings;
using UsbHelper.App.Tests.Settings;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.Database;
using UsbHelper.Core.Detection;
using UsbHelper.Core.Diagnostics;
using UsbHelper.Core.Topology;
using static UsbHelper.App.Tests.Licensing.UnlockCodeTests;

namespace UsbHelper.App.Tests;

public class MainViewModelTests
{
    private static UsbNode Device(string id) => new(id, UsbNodeKind.Device, id, []);

    private static IReadOnlyList<DisplayMonitor> External(int count) =>
        [.. Enumerable.Range(1, count).Select(i => new DisplayMonitor($"M{i}", $"Monitor {i}", MonitorOutput.Hdmi))];

    private static UsbNode Port(string hubId, int number, UsbNode? child) =>
        new($"{hubId}|port{number}", UsbNodeKind.Port, $"Port {number}", child == null ? [] : [child]) { PortNumber = number };

    private static UsbNode Hub(string id, params UsbNode?[] ports) =>
        new(id, UsbNodeKind.Hub, id, ports.Select((child, index) => Port(id, index + 1, child)).ToList());

    // Controller > root hub (port 1: hub with keyboard and an empty port, port 2: mouse).
    private static readonly IReadOnlyList<UsbNode> Desk =
        [new UsbNode("C1", UsbNodeKind.Controller, "Controller", [Hub("ROOT", Hub("HUB", Device("KEYBOARD"), null), Device("MOUSE"))])];

    private static MainViewModel NewViewModel() => new(null, [], new ComputerIdentity(null, null));

    private static NodeViewModel Item(MainViewModel viewModel, string id) => Find(viewModel.Roots, id) ?? throw new KeyNotFoundException(id);

    private static NodeViewModel? Find(IEnumerable<NodeViewModel> items, string id) =>
        items.Select(item => item.Id == id ? item : Find(item.Children, id)).FirstOrDefault(found => found != null);

    // #370: the first row of the tree by port that is on the controller, or null when none is shown.
    private static NodeViewModel? Group(MainViewModel viewModel, string controllerId) =>
        viewModel.Roots[0].Children.FirstOrDefault(item => item.GroupControllerIds.Contains(controllerId));

    private static IEnumerable<NodeViewModel> All(IEnumerable<NodeViewModel> items) => items.SelectMany(item => All(item.Children).Prepend(item));

    [Theory]
    [InlineData(ConnectionStatus.Green, "#2E7D32")]
    [InlineData(ConnectionStatus.Grey, "#9E9E9E")]
    [InlineData(ConnectionStatus.Orange, "#EF6C00")]
    [InlineData(ConnectionStatus.Purple, "#8E24AA")]
    [InlineData(ConnectionStatus.Red, "#C62828")]
    public void EachStatusHasItsOwnColour(ConnectionStatus status, string colour)
    {
        Assert.Equal(colour, StatusColors.Hex(status));
        Assert.False(string.IsNullOrWhiteSpace(StatusColors.Text(StatusLabels.Of(status))));
    }

    [Fact]
    public void ShowsLoadingUntilTheTreeArrives()
    {
        var viewModel = NewViewModel();

        Assert.True(viewModel.IsLoading);
        Assert.Empty(viewModel.Roots);

        viewModel.Load(Desk);

        Assert.False(viewModel.IsLoading);
        Assert.NotEmpty(viewModel.Roots);
    }

    // #86: the window opens before anything is read; each stage is shown before its data arrives.
    [Fact]
    public void ShowsEachLoadingStageBeforeItsData()
    {
        var log = new EventLog();
        var displaysRead = 0;
        var viewModel = new MainViewModel(new ComputerIdentity("Dell Inc.", "Latitude 7450", MachineName: "DESK-1"), () =>
        {
            displaysRead++;
            return External(2);
        }, log);

        Assert.True(viewModel.IsLoading);
        Assert.Equal(Strings.LoadingDatabase, viewModel.LoadingStage);
        Assert.Empty(viewModel.OperatingSystems);
        Assert.Empty(viewModel.Computers);
        Assert.Equal("Dell Inc. Latitude 7450", viewModel.HostName);

        var changed = new List<string?>();
        viewModel.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        viewModel.LoadDatabase(DatabaseFolder.Load("Dell Inc.", "Latitude 7450", "verified", name: "Dell Latitude 14 7450"), []);

        Assert.Equal(Strings.ReadingDevices, viewModel.LoadingStage);
        Assert.Equal(2, viewModel.OperatingSystems.Count); // The platform profile and the computer's chip.
        Assert.Single(viewModel.Computers);
        Assert.Equal("Dell Latitude 14 7450", viewModel.HostName);
        Assert.Contains(nameof(MainViewModel.HostName), changed);
        Assert.Empty(viewModel.Roots);

        viewModel.ReadingDisplays();

        Assert.Equal(Strings.ReadingDisplays, viewModel.LoadingStage);
        Assert.Empty(viewModel.Roots);
        Assert.Equal(0, displaysRead);

        viewModel.Load(Desk, monitors: External(2));

        Assert.False(viewModel.IsLoading);
        Assert.NotEmpty(viewModel.Roots);
        Assert.Equal(0, displaysRead); // The first refresh uses the count read off the UI thread.
        Assert.Contains("Database loaded: 2 platform profiles, 1 computer profiles, 1 guides", log.Entries.Select(entry => entry.Text));
    }

    [Fact]
    public void DatabaseErrorsArriveWithTheirStage()
    {
        var viewModel = new MainViewModel(new ComputerIdentity(null, null));

        Assert.False(viewModel.HasDatabaseErrors);
        var changed = new List<string?>();
        viewModel.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        viewModel.LoadDatabase(null, [new DatabaseError("base.yaml", 2, "bad")]);

        Assert.True(viewModel.HasDatabaseErrors);
        Assert.Equal(["base.yaml:2: bad"], viewModel.DatabaseErrors);
        Assert.Contains(nameof(MainViewModel.HasDatabaseErrors), changed);
        Assert.Equal(Strings.ReadingDevices, viewModel.LoadingStage);
    }

    // The rows the window shows (#264), top down: a port with something on it is no row of its own.
    private static IEnumerable<NodeViewModel> Shown(IEnumerable<NodeViewModel> items) => items.SelectMany(item => Shown(item.Rows).Prepend(item));

    // The window's rows as text: the guide and elbow columns the view draws, then the id.
    private static IEnumerable<string> Drawn(MainViewModel viewModel) =>
        Shown(viewModel.Roots).Select(item => (item.HasLine
            ? string.Concat(item.Guides.Select(trunk => trunk != null ? "| " : "  ")) + (item.IsLastRow ? "`-" : "|-")
            : "") + item.Id);

    [Fact]
    public void TreeShowsControllersHubsOccupiedPortsAndDevices()
    {
        var viewModel = NewViewModel();

        viewModel.Load(Desk);

        // #370: a row per port of the computer, with its half below; no controller or root hub rows.
        Assert.Equal(["host", "port|ROOT|port1", "ROOT|port1", "HUB", "HUB|port1", "KEYBOARD", "port|ROOT|port2", "ROOT|port2", "MOUSE"],
            All(viewModel.Roots).Select(item => item.Id)); // HUB|port2 is empty.
        Assert.Null(Item(viewModel, "port|ROOT|port1").Status); // Port rows and ports have no line of their own.
        Assert.Equal(ConnectionStatus.Grey, Item(viewModel, "KEYBOARD").Status); // No profile: limits unknown.
        Assert.Equal(StatusColors.Hex(ConnectionStatus.Grey), Item(viewModel, "KEYBOARD").LineColor);
    }

    [Fact]
    public void TreeLinesShowTrunksAndLastChildren()
    {
        var viewModel = NewViewModel();

        viewModel.Load(Desk);

        Assert.Equal(
            [
                "host",
                "|-port|ROOT|port1",
                "| `-HUB",
                "|   `-KEYBOARD",
                "`-port|ROOT|port2",
                "  `-MOUSE",
            ],
            Drawn(viewModel));
    }

    // Each item's line colours, as status letters (G green, U grey, P purple, R red; "-" for a line with nothing below
    // it that has a status): guides, the parent's trunk above and below the elbow, the elbow, then the item's own trunk.
    private static string Painted(NodeViewModel item)
    {
        static string Letter(string? hex) => hex switch
        {
            null => " ",
            StatusColors.Trunk => "-",
            _ when hex == StatusColors.Hex(ConnectionStatus.Green) => "G",
            _ when hex == StatusColors.Hex(ConnectionStatus.Grey) => "U",
            _ when hex == StatusColors.Hex(ConnectionStatus.Purple) => "P",
            _ when hex == StatusColors.Hex(ConnectionStatus.Red) => "R",
            _ => "?",
        };
        var line = item.HasLine ? $"{Letter(item.TrunkAboveColor)}{Letter(item.TrunkBelowColor)}{Letter(item.ElbowColor)}" : "";
        return $"{string.Concat(item.Guides.Select(Letter))}|{line}|{(item.ShowsChildren ? Letter(item.TrunkColor) : " ")} {item.Id}";
    }

    [Fact]
    public void AllGreenTreeIsGreenUpToTheHost()
    {
        var viewModel = TwoProfiles();
        viewModel.Computers.Single().IsChecked = true;

        Assert.Equal(
            [
                "||G host",
                "|GGG|G port|ROOT|port1",
                "G|G G|G HUB",
                "G |G G|  KEYBOARD",
                "|G G|G port|ROOT|port2",
                " |G G|  MOUSE",
            ],
            Shown(viewModel.Roots).Select(Painted));
    }

    [Fact]
    public void UnstableDeviceColoursItsPathToTheHostAndLeavesItsSiblingsGreen()
    {
        var viewModel = TwoProfiles();
        viewModel.Computers.Single().IsChecked = true;

        Item(viewModel, "HUB").Mark = CableMark.OfTiers(5); // KEYBOARD: tier 8, purple; HUB itself: tier 7, green.

        Assert.Equal(
            [
                "||P host",
                "|PGP|P port|ROOT|port1", // The trunk below goes on to the green mouse's port; the elbow keeps the port's status.
                "G|P G|P HUB",
                "G |P P|  KEYBOARD",
                "|G G|G port|ROOT|port2",
                " |G G|  MOUSE",
            ],
            Shown(viewModel.Roots).Select(Painted));
    }

    [Fact]
    public void DisconnectedDeviceColoursItsPathRed()
    {
        var viewModel = TwoProfiles();
        viewModel.Computers.Single().IsChecked = true;

        viewModel.Apply([new UsbChange(UsbChangeKind.Removed, "HUB", Port("HUB", 1, null))]);

        Assert.Equal(
            [
                "||R host",
                "|RGR|R port|ROOT|port1",
                "G|R G|R HUB",
                "G |R R|  KEYBOARD",
                "|G G|G port|ROOT|port2",
                " |G G|  MOUSE",
            ],
            Shown(viewModel.Roots).Select(Painted));
    }

    [Fact]
    public void LinesWithNoStatusBelowThemKeepTheTrunkColour()
    {
        var viewModel = NewViewModel();

        viewModel.Load([new UsbNode("C1", UsbNodeKind.Controller, "Controller", [Hub("ROOT", Hub("HUB", (UsbNode?)null))])]);

        Assert.Equal(StatusColors.Hex(ConnectionStatus.Grey), Item(viewModel, "HUB").ElbowColor); // No profile: unknown.
        Assert.Equal(StatusColors.Trunk, Item(viewModel, "HUB").TrunkColor); // HUB shows no children.
        Assert.Equal(StatusColors.Hex(ConnectionStatus.Grey), Item(viewModel, "ROOT|port1").ElbowColor);
    }

    [Fact]
    public void HostIsTheOnlyRootAndEveryControllerIsItsChild()
    {
        var viewModel = NewViewModel();

        viewModel.Load([.. Desk, new UsbNode("C2", UsbNodeKind.Controller, "Controller 2", [Hub("ROOT2", Device("STICK"))])]);

        var host = Assert.Single(viewModel.Roots);
        Assert.Equal(NodeViewModel.HostId, host.Id);
        Assert.False(host.HasLine);
        Assert.Null(host.Status);
        Assert.Equal("Hubs: 1, devices: 3, deepest tier: 3", host.Counts); // #210.
        // #370: a row per port of the computer, of every controller.
        Assert.Equal(["port|ROOT|port1", "port|ROOT|port2", "port|ROOT2|port1"], host.Children.Select(item => item.Id));
        Assert.All(host.Children, port => Assert.True(port.HasLine));
        // The lines start at the host: its trunk runs down to the last port.
        Assert.Equal(["host", "|-port|ROOT|port1", "| `-HUB", "|   `-KEYBOARD"], Drawn(viewModel).Take(4));
        Assert.Equal(["`-port|ROOT2|port1", "  `-STICK"], Drawn(viewModel).Skip(6));
    }

    [Fact]
    public void HostIsNamedAfterTheMatchingComputerProfile()
    {
        var database = DatabaseFolder.Load("Dell Inc.", "Latitude 7450", "verified", name: "Dell Latitude 14 7450");
        var viewModel = new MainViewModel(database, [], new ComputerIdentity("Dell Inc.", "Latitude 7450", MachineName: "DESK-1"));

        viewModel.Load(Desk);

        Assert.Equal("Dell Latitude 14 7450", Assert.Single(viewModel.Roots).Text);
    }

    [Theory]
    [InlineData("Dell Inc.", "Latitude 7450", "DESK-1", "Dell Inc. Latitude 7450")] // No profile matches.
    [InlineData(null, null, "DESK-1", "DESK-1")]
    [InlineData(" ", "", "DESK-1", "DESK-1")]
    public void HostNameFallsBackToManufacturerAndModelThenTheMachineName(string? manufacturer, string? model, string machine, string expected)
    {
        var database = DatabaseFolder.Load("Apple Inc.", "Mac17,5", "verified", name: "MacBook Neo");
        var viewModel = new MainViewModel(database, [], new ComputerIdentity(manufacturer, model, MachineName: machine));

        viewModel.Load(Desk);

        Assert.Equal(expected, Assert.Single(viewModel.Roots).Text);
    }

    [Fact]
    public void HostOfAMatchingProfileWithoutANameIsManufacturerAndModel()
    {
        var database = DatabaseFolder.Load("Dell Inc.", "Latitude 7450", "verified");
        var viewModel = new MainViewModel(database, [], new ComputerIdentity("Dell Inc.", "Latitude 7450", MachineName: "DESK-1"));

        viewModel.Load(Desk);

        Assert.Equal("Dell Inc. Latitude 7450", Assert.Single(viewModel.Roots).Text);
    }

    [Fact]
    public void HostWithoutAnyNameIsThisComputer()
    {
        var viewModel = NewViewModel();

        viewModel.Load(Desk);

        Assert.Equal(Strings.ThisComputer, Assert.Single(viewModel.Roots).Text);
    }

    [Fact]
    public void HostItemSurvivesUpdates()
    {
        var viewModel = NewViewModel();
        viewModel.Load(Desk);
        var host = viewModel.Roots.Single();
        var controller = Group(viewModel, "C1")!;

        viewModel.Apply([new UsbChange(UsbChangeKind.Added, "HUB", Port("HUB", 2, Device("STICK")))]);

        Assert.Same(host, viewModel.Roots.Single());
        Assert.Same(controller, Group(viewModel, "C1")!);
    }

    [Fact]
    public void TreeLinesFollowANewSibling()
    {
        var viewModel = NewViewModel();
        viewModel.Load(Desk);

        viewModel.Apply([new UsbChange(UsbChangeKind.Added, "HUB", Port("HUB", 2, Device("STICK")))]);

        Assert.Equal(
            [
                "host",
                "|-port|ROOT|port1",
                "| `-HUB",
                "|   |-KEYBOARD",
                "|   `-STICK",
                "`-port|ROOT|port2",
                "  `-MOUSE",
            ],
            Drawn(viewModel));
    }

    [Fact]
    public void TreeLinesFollowARemovedLastChildAndADisconnectedDevice()
    {
        var viewModel = NewViewModel();
        viewModel.Load(Desk);

        // MOUSE is unplugged and stays at its port; then the dock hub's keyboard goes away and is cleared.
        viewModel.Apply([new UsbChange(UsbChangeKind.Removed, "ROOT", Port("ROOT", 2, null))]);
        viewModel.Apply([new UsbChange(UsbChangeKind.Removed, "HUB", Port("HUB", 1, null))]);
        viewModel.Disconnected.First(item => item.Text.StartsWith("KEYBOARD", StringComparison.Ordinal)).Clear.Execute(null);

        Assert.Equal(
            [
                "host",
                "|-port|ROOT|port1",
                "| `-HUB",
                "`-port|ROOT|port2",
                "  `-MOUSE",
            ],
            Drawn(viewModel));
        Assert.True(Item(viewModel, "MOUSE").IsDisconnected);

        viewModel.Disconnected.Single().Clear.Execute(null);

        Assert.Equal(["host", "`-port|ROOT|port1", "  `-HUB"], Drawn(viewModel)); // An empty port has no row.
    }

    [Fact]
    public void PortWithAProblemOrADisconnectedDeviceIsShown()
    {
        var viewModel = NewViewModel();
        viewModel.Load(Desk);

        viewModel.Apply(
            [
                new UsbChange(UsbChangeKind.Changed, "HUB", Port("HUB", 2, null) with { Problem = "Could not read the port." }),
                new UsbChange(UsbChangeKind.Removed, "ROOT", Port("ROOT", 2, null)),
            ]);

        Assert.NotNull(Find(viewModel.Roots, "HUB|port2"));
        Assert.NotNull(Find(viewModel.Roots, "ROOT|port2"));
    }

    [Fact]
    public void PortFoldsIntoTheRowOfItsHubOrDevice()
    {
        var viewModel = NewViewModel();

        viewModel.Load(Desk);

        Assert.Equal(["host", "port|ROOT|port1", "HUB", "KEYBOARD", "port|ROOT|port2", "MOUSE"], Shown(viewModel.Roots).Select(item => item.Id));
        Assert.Equal("1", Item(viewModel, "KEYBOARD").PortNumber);
        // #370: a computer port is its own row, with the port box; what is on it needs none.
        Assert.Equal("1", Item(viewModel, "port|ROOT|port1").PortNumber);
        Assert.Equal("Port 2", Item(viewModel, "port|ROOT|port2").PortName);
        Assert.Null(Item(viewModel, "HUB").PortNumber);
        Assert.Null(Item(viewModel, "MOUSE").PortNumber);
    }

    [Fact]
    public void FoldedRowsStayTheSameItemsWhenTheTreeChanges()
    {
        var viewModel = NewViewModel();
        viewModel.Load(Desk);
        var hub = Shown(viewModel.Roots).Single(item => item.Id == "HUB");

        viewModel.Apply([new UsbChange(UsbChangeKind.Added, "HUB", Port("HUB", 2, Device("STICK")))]);

        Assert.Same(hub, Shown(viewModel.Roots).Single(item => item.Id == "HUB")); // So a selected row stays selected.
        Assert.Equal(["KEYBOARD", "STICK"], hub.Rows.Select(item => item.Id));
        Assert.Equal("2", Item(viewModel, "STICK").PortNumber);
    }

    [Fact]
    public void UsbCBadgeOfAFoldedPortIsOnItsRow()
    {
        var viewModel = NewViewModel();
        var root = Hub("ROOT", Device("PHONE"), Device("MOUSE"), Device("STICK"));
        root = root with { Children = [root.Children[0] with { UsbC = true }, root.Children[1] with { UsbC = false }, root.Children[2]] };

        viewModel.Load([new UsbNode("C1", UsbNodeKind.Controller, "Controller", [root])]);

        // #370: the computer's ports are rows; the badge is on the port's row.
        Assert.Equal(Strings.UsbCPort, Item(viewModel, "port|ROOT|port1").PortBadge);
        Assert.Null(Item(viewModel, "port|ROOT|port2").PortBadge);
        Assert.Null(Item(viewModel, "port|ROOT|port3").PortBadge); // Unknown shows nothing.
        Assert.Null(Item(viewModel, "PHONE").PortBadge);
    }

    [Fact]
    public void PortWithAProblemKeepsItsOwnRow()
    {
        var viewModel = NewViewModel();
        viewModel.Load(Desk);

        viewModel.Apply(
            [
                new UsbChange(UsbChangeKind.Changed, "HUB", Port("HUB", 2, null) with { Problem = "Could not read the port." }),
                new UsbChange(UsbChangeKind.Changed, "ROOT", Port("ROOT", 2, Device("MOUSE")) with { Problem = "Over current.", UsbC = true }),
            ]);

        Assert.Equal(["host", "port|ROOT|port1", "HUB", "KEYBOARD", "HUB|port2", "port|ROOT|port2", "ROOT|port2", "MOUSE"], Shown(viewModel.Roots).Select(item => item.Id));
        Assert.Equal("Port 2: Over current.", Item(viewModel, "ROOT|port2").Text);
        Assert.Equal(Strings.UsbCPort, Item(viewModel, "ROOT|port2").PortBadge);
        Assert.Null(Item(viewModel, "MOUSE").PortNumber); // The port's own row is right above it.
        Assert.Null(Item(viewModel, "MOUSE").PortBadge);
        Assert.True(Item(viewModel, "MOUSE").CanMark);
    }

    [Fact]
    public void DisconnectedDeviceKeepsItsRowAtItsLastPort()
    {
        var viewModel = NewViewModel();
        viewModel.Load(Desk);

        viewModel.Apply([new UsbChange(UsbChangeKind.Removed, "ROOT", Port("ROOT", 2, null))]);

        Assert.Equal(["host", "port|ROOT|port1", "HUB", "KEYBOARD", "port|ROOT|port2", "MOUSE"], Shown(viewModel.Roots).Select(item => item.Id));
        var mouse = Item(viewModel, "MOUSE");
        Assert.True(mouse.IsDisconnected);
        Assert.Equal("2", Item(viewModel, "port|ROOT|port2").PortNumber); // #370: the port keeps its row.
        Assert.Equal(Strings.WordMissing, mouse.StatusWord);
        Assert.False(mouse.CanMark);
    }

    [Fact]
    public void RowShowsItsTintOnlyWhenNotStable()
    {
        var viewModel = TwoProfiles();
        viewModel.Computers.Single().IsChecked = true; // max_tiers 7: everything is stable.

        var keyboard = Item(viewModel, "KEYBOARD");
        Assert.Equal(ConnectionStatus.Green, keyboard.Status);
        Assert.Equal(StatusColors.None, keyboard.RowTint);
        Assert.Equal(Strings.WordWithinLimits, keyboard.StatusWord); // The tree as text keeps the word.
        Assert.Equal(StatusColors.None, Group(viewModel, "C1")!.RowTint);

        Item(viewModel, "HUB").Mark = CableMark.OfTiers(5); // KEYBOARD: tier 8.

        Assert.Equal(Strings.WordExceedsLimit, keyboard.StatusWord);
        Assert.Equal(StatusColors.Tint(ConnectionStatus.Purple), keyboard.RowTint);
        Assert.Equal(StatusColors.None, Item(viewModel, "HUB").RowTint); // Tier 7, 1 hub: still stable.
    }

    [Fact]
    public void HostRowSaysHostAndTextKeepsTheName()
    {
        var viewModel = NewViewModel();

        viewModel.Load(Desk);

        Assert.StartsWith(Strings.HostRow, viewModel.Roots[0].RowText); // "HOST - This computer" or "HOST - Raw Tree".
        Assert.False(viewModel.Roots[0].IsSimulated);
        Assert.Equal(viewModel.HostName, viewModel.Roots[0].Text); // Copied tree and report keep the name.
        Assert.Equal("KEYBOARD", Item(viewModel, "KEYBOARD").RowText);
    }

    // #538: the window says brand and model, short; exports keep the full name.
    [Theory]
    [InlineData("ASUSTeK COMPUTER INC.", "ROG Strix G713RW", "ASUSTeK ROG Strix G713RW")]
    [InlineData("Apple Inc.", "MacBook Pro (16-inch, 2021)", "Apple MacBook Pro (16-inch, 2021)")]
    [InlineData("Dell Inc.", "Dell Pro 14", "Dell Pro 14")]
    [InlineData("LENOVO", "ThinkPad X1", "LENOVO ThinkPad X1")]
    public void BrandAndModelIsShort(string manufacturer, string model, string expected) =>
        Assert.Equal(expected, MainViewModel.BrandAndModel(manufacturer, model));

    // #538: two Macs share a name; the result lines tell systems apart by name, so both keep their full label.
    [Fact]
    public void ComputersWithTheSameShortNameKeepTheirFullLabels()
    {
        var profile = DatabaseFolder.Load("Apple Inc.", "MacBookPro18,1", "verified", name: "MacBook Pro").Computers.Values.Single();
        var twins = new[] { new ProfileOption("MacBook Pro (MacBookPro18,1)", profile), new ProfileOption("MacBook Pro (MacBookPro18,2)", profile) };
        Assert.All(twins, twin => Assert.Equal("Apple MacBook Pro", twin.ShortLabel));

        ProfileOption.KeepShortLabelsUnique(twins);

        Assert.Equal(["MacBook Pro (MacBookPro18,1)", "MacBook Pro (MacBookPro18,2)"], twins.Select(twin => twin.ShortLabel));
    }

    [Theory]
    [InlineData(null, null, "")]
    [InlineData("Dell Inc.", null, "Detected: Dell Inc.")]
    [InlineData(null, "Latitude 7450", "Detected: Latitude 7450")]
    [InlineData(" ", "", "")]
    public void AMissingMakerOrModelIsLeftOutNeverCalledUnknown(string? maker, string? model, string expected)
    {
        var viewModel = new MainViewModel(null, [], new ComputerIdentity(maker, model));

        Assert.Equal(expected, viewModel.DetectedComputer);
        Assert.DoesNotContain("nknown", viewModel.DetectedComputerDetail);
    }

    [Fact]
    public void TheWindowSaysBrandAndModel()
    {
        var viewModel = TwoProfiles();

        Assert.Equal("Detected: Dell Latitude 7450", viewModel.DetectedComputer);
        Assert.Equal("Detected: Dell Inc. Latitude 7450", viewModel.DetectedComputerDetail);
        Assert.Equal(LatitudeShort, viewModel.Computers.Single().ShortLabel);
        Assert.Equal(Latitude, viewModel.Computers.Single().Label);
    }

    [Fact]
    public void UnknownRowShowsItsTint()
    {
        var viewModel = NewViewModel();

        viewModel.Load(Desk); // No profile: limits unknown.

        Assert.Equal(Strings.WordNotEnoughEvidence, Item(viewModel, "KEYBOARD").StatusWord);
        Assert.Equal("#1A9E9E9E", Item(viewModel, "KEYBOARD").RowTint);
    }

    [Fact]
    public void MarkOnAFoldedRowIsKeptOnItsPort()
    {
        var viewModel = TwoProfiles();
        viewModel.Computers.Single().IsChecked = true; // max_tiers 7; the keyboard is on tier 3.
        var hub = Shown(viewModel.Roots).Single(item => item.Id == "HUB");
        Assert.Equal("ROOT|port1", hub.PortId);
        Assert.True(hub.CanMark);

        hub.Mark = CableMark.OfTiers(5);

        Assert.Equal(ConnectionStatus.Purple, Item(viewModel, "KEYBOARD").Status); // Tier 8.
        Assert.Equal(ConnectionStatus.Green, Item(viewModel, "MOUSE").Status);
        Assert.Same(hub, Shown(viewModel.Roots).Single(item => item.Id == "HUB"));
        Assert.True(hub.IsUserMarked);
        Assert.Equal(string.Format(CultureInfo.CurrentCulture, Strings.MarkTiers, 5), hub.MarkBadge);

        hub.Mark = null;

        Assert.Equal(ConnectionStatus.Green, Item(viewModel, "KEYBOARD").Status);
        Assert.False(hub.IsUserMarked);
    }

    [Fact]
    public void ResetClearsThisLineAndResetAllClearsEveryMark()
    {
        var viewModel = TwoProfiles();
        viewModel.Computers.Single().IsChecked = true;
        var hub = Item(viewModel, "HUB");
        hub.Mark = CableMark.OfTiers(5);
        hub.CableMetresText = "12";
        Item(viewModel, "KEYBOARD").Mark = CableMark.OfHubs(1);

        Item(viewModel, "HUB").ResetMark.Execute(null);

        Assert.False(Item(viewModel, "HUB").IsUserMarked);
        Assert.Equal("5", Item(viewModel, "HUB").CableMetresText);
        Assert.True(Item(viewModel, "KEYBOARD").IsUserMarked);

        Item(viewModel, "HUB").Mark = CableMark.OfTiers(5);
        Item(viewModel, "KEYBOARD").CableMetresText = "9";
        Item(viewModel, "MOUSE").ResetAllMarks.Execute(null);

        Assert.False(Item(viewModel, "HUB").IsUserMarked);
        Assert.False(Item(viewModel, "KEYBOARD").IsUserMarked);
        Assert.Equal("5", Item(viewModel, "KEYBOARD").CableMetresText);
        Assert.Equal(ConnectionStatus.Green, Item(viewModel, "KEYBOARD").Status);
    }

    [Fact]
    public void DisplayLinkDeviceIsShownAsADisplayAndItsHubsSayTheyHaveOne()
    {
        var viewModel = NewViewModel();
        var adapter = Device("DL") with { VendorId = 0x17E9, ProductId = 0x6006 };

        viewModel.Load([new UsbNode("C1", UsbNodeKind.Controller, "Controller", [Hub("ROOT", Hub("DOCK", adapter, Device("KEYBOARD")), Hub("HUB", Device("MOUSE")))])]);

        Assert.True(Item(viewModel, "DL").IsDisplay);
        Assert.Equal(Strings.DisplayLinkDevice, Item(viewModel, "DL").DisplayNote);
        Assert.Equal(Strings.HubHasDisplay, Item(viewModel, "DOCK").DisplayNote);
        // Nothing else: not a hub without one, not the ports (#370: no root hub row), not the other devices.
        Assert.Equal(["DOCK", "DL"], All(viewModel.Roots).Where(item => item.DisplayNote != null).Select(item => item.Id));
        Assert.Equal(["DL"], All(viewModel.Roots).Where(item => item.IsDisplay).Select(item => item.Id));
    }

    [Fact]
    public void UnpluggedDisplayLinkDeviceIsNoLongerShownAsADisplay()
    {
        var viewModel = NewViewModel();
        var adapter = Device("DL") with { VendorId = 0x17E9 };
        viewModel.Load([new UsbNode("C1", UsbNodeKind.Controller, "Controller", [Hub("ROOT", Hub("DOCK", adapter))])]);

        viewModel.Apply([new UsbChange(UsbChangeKind.Removed, "DOCK", Port("DOCK", 1, null))]);

        Assert.True(Item(viewModel, "DL").IsDisconnected);
        Assert.False(Item(viewModel, "DL").IsDisplay);
        Assert.DoesNotContain(All(viewModel.Roots), item => item.DisplayNote != null);
    }

    [Fact]
    public void HubsAndDevicesShowTheirResultWordInTheirColour()
    {
        var viewModel = NewViewModel();

        viewModel.Load(Desk);

        var keyboard = Item(viewModel, "KEYBOARD");
        Assert.Equal(Strings.WordNotEnoughEvidence, keyboard.StatusWord);
        Assert.Equal(keyboard.LineColor, keyboard.ElbowColor);
        Assert.True(keyboard.HasStatus);
        var port = Item(viewModel, "ROOT|port1");
        Assert.Null(port.StatusWord);
        Assert.Equal(keyboard.LineColor, port.ElbowColor); // A port's elbow takes the worst status below it.
        Assert.False(port.HasStatus);
    }

    [Fact]
    public void EachControllerShowsItsHubCountAndDeepestTier()
    {
        var viewModel = NewViewModel();
        IReadOnlyList<UsbNode> tree =
        [
            .. Desk,
            new UsbNode("C2", UsbNodeKind.Controller, "Controller 2", [Hub("ROOT2", Device("CAMERA"))]),
        ];

        viewModel.Load(tree);

        // #370: the controllers are no rows; the host counts both. HUB is tier 2; KEYBOARD behind it is tier 3.
        Assert.Equal("Hubs: 1, devices: 3, deepest tier: 3", Item(viewModel, NodeViewModel.HostId).Counts);
        // Each computer port has its own counts, so one port can be checked; hubs and devices have none.
        Assert.Equal(["Hubs: 1, devices: 1, deepest tier: 3", "Hubs: 0, devices: 1, deepest tier: 2", "Hubs: 0, devices: 1, deepest tier: 2"],
            viewModel.Roots[0].Children.Select(item => item.Counts).OfType<string>());
        Assert.All(All(viewModel.Roots).Where(item => item.Id != NodeViewModel.HostId && item.PortName == null), item => Assert.Null(item.Counts));
    }

    // Owner decision in #208: the host shows the hubs of all controllers and the deepest tier of any of them.
    [Fact]
    public void TheHostShowsTotalHubsAndTheDeepestTier()
    {
        var viewModel = NewViewModel();
        // C1: 1 hub, tier 3. C2: DOCK tier 2, INNER tier 3, D tier 4; 2 hubs.
        var dock = new UsbNode("C2", UsbNodeKind.Controller, "Controller 2", [Hub("ROOT2", Hub("DOCK", Hub("INNER", Device("D"))))]);

        viewModel.Load([.. Desk, dock]);

        Assert.Equal("Hubs: 3, devices: 3, deepest tier: 4", Item(viewModel, NodeViewModel.HostId).Counts);

        Item(viewModel, "KEYBOARD").Mark = CableMark.OfHubs(2); // KEYBOARD: tier 5, and the mark adds 2 hubs (#307).

        Assert.Equal("Hubs: 5, devices: 3, deepest tier: 5", Item(viewModel, NodeViewModel.HostId).Counts);
    }

    [Fact]
    public void TheHostCountsAreMinimumsWhenAHubOnAnyControllerCannotBeRead()
    {
        var viewModel = NewViewModel();
        var broken = new UsbNode("C2", UsbNodeKind.Controller, "Controller 2", [Hub("ROOT2", new UsbNode("BAD", UsbNodeKind.Hub, "BAD", []))]);

        viewModel.Load([.. Desk, broken]);

        Assert.Equal("Hubs: at least 2, devices: at least 2, deepest tier: at least 3", Item(viewModel, NodeViewModel.HostId).Counts);
    }

    [Fact]
    public void OnlyAPortWindowsCallsUsbCIsLabelledUsbC()
    {
        var viewModel = NewViewModel();
        var root = Hub("ROOT", Device("PHONE"), Device("MOUSE"), Device("STICK"));
        root = root with { Children = [root.Children[0] with { UsbC = true }, root.Children[1] with { UsbC = false }, root.Children[2]] };

        viewModel.Load([new UsbNode("C1", UsbNodeKind.Controller, "Controller", [root])]);

        Assert.Equal(Strings.UsbCPort, Item(viewModel, "ROOT|port1").PortType);
        Assert.Null(Item(viewModel, "ROOT|port2").PortType);
        Assert.Null(Item(viewModel, "ROOT|port3").PortType); // Unknown shows nothing.
        Assert.Null(Item(viewModel, "PHONE").PortType);
        Assert.Equal(Strings.UsbCPort, Item(viewModel, "port|ROOT|port1").PortType); // #370: and on the port's row.
    }

    [Fact]
    public void ControllerCountsLeaveOutTheBuiltInHub()
    {
        var viewModel = NewViewModel();
        // Root port 1 is wired to a built-in hub; its port 1 is the laptop's own socket, with a mouse.
        var builtIn = Hub("INTERNAL", Device("MOUSE"));
        builtIn = builtIn with { Children = [builtIn.Children[0] with { UserConnectable = true }] };
        var root = Hub("ROOT", builtIn);
        root = root with { Children = [root.Children[0] with { UserConnectable = false }] };

        viewModel.Load([new UsbNode("C1", UsbNodeKind.Controller, "Controller", [root])]);

        Assert.Equal("Hubs: 0, devices: 1, deepest tier: 2", Item(viewModel, NodeViewModel.HostId).Counts);
    }

    // #195: a USB 3 hub is one hub on each bus; the line shows both buses instead of adding the halves up.
    private static UsbNode RootWithBuses(string id, UsbNode usb2Hub, UsbNode usb3Hub)
    {
        static UsbNode OnBus(UsbNode hub, UsbBus bus) => hub with
        {
            Children = hub.Children.Select(port => port with
            {
                Bus = bus,
                Children = port.Children.Select(child => child.Kind == UsbNodeKind.Hub ? OnBus(child, bus) : child).ToList(),
            }).ToList(),
        };
        var root = Hub(id, OnBus(usb2Hub, UsbBus.Usb2), OnBus(usb3Hub, UsbBus.Usb3));
        return root with { Children = [root.Children[0] with { Bus = UsbBus.Usb2 }, root.Children[1] with { Bus = UsbBus.Usb3 }] };
    }

    // #359, #370: a USB4 dock is a router: its own row below the port, and the counts add "USB4 routers: 1", not a USB 4 hub.
    [Fact]
    public void AUsb4DockShowsAsARouterBelowItsPort()
    {
        var viewModel = NewViewModel();
        var root = RootWithBuses("ROOT", Hub("HUB-USB2", Device("KEYBOARD")), Hub("HUB-USB3", (UsbNode?)null));
        root = root with { Children = [root.Children[0], root.Children[1] with { Children = [] }] };

        viewModel.Load([new UsbNode("C1", UsbNodeKind.Controller, "Controller", [root])
            { Usb4Routers = 1, Usb4Link = "thunderboltusb4_bus_0: PS9010" }]);

        var router = Assert.Single(Item(viewModel, "port|ROOT|port1").Rows);
        Assert.Equal("USB4 dock: PS9010 (router, depth 1)", router.Text);
        Assert.Equal(["HUB-USB2"], router.Rows.Select(row => row.Id));
        var host = Item(viewModel, NodeViewModel.HostId);
        Assert.Equal("Hubs: 1 (1+0) · USB4 routers: 1, devices: 1, deepest tier: 3", host.Counts);
        Assert.Equal(") · USB4 routers: 1, devices: 1, deepest tier: 3", host.CountsTail);
        Assert.Equal("Hubs: 1 (1+0) · USB4 routers: 1", viewModel.BusCountsHubs);
    }

    // #370: with something on two ports of the router's controller, the system does not say which port has the router.
    [Fact]
    public void ARouterOnAControllerWithTwoPortsInUseIsNotPlaced()
    {
        var viewModel = NewViewModel();
        var root = RootWithBuses("ROOT", Hub("HUB-USB2", Device("KEYBOARD")), Hub("HUB-USB3", Device("DISK")));

        viewModel.Load([new UsbNode("C1", UsbNodeKind.Controller, "Controller", [root])
            { Usb4Routers = 1, Usb4Link = "thunderboltusb4_bus_0: PS9010" }]);

        Assert.All(Item(viewModel, NodeViewModel.HostId).Rows.Take(2), port => Assert.DoesNotContain(port.Rows, row => row.Id.StartsWith("usb4|", StringComparison.Ordinal)));
        var other = Item(viewModel, PortTree.OtherId);
        Assert.Contains("PS9010: on Controller, which has 2 ports in use; the system does not say which one it is on.", other.RowTip);
    }

    // #359 review: without a known bus the row still shows the routers.
    [Fact]
    public void TheRoutersShowAlsoWithoutAKnownBus()
    {
        var viewModel = NewViewModel();

        viewModel.Load([new UsbNode("C1", UsbNodeKind.Controller, "Controller", [Hub("ROOT", Hub("HUB", Device("KEYBOARD")))])
            { Usb4Routers = 1 }]);

        Assert.Equal("USB4 router (depth 1)", Assert.Single(Item(viewModel, "port|ROOT|port1").Rows).Text);
        var host = Item(viewModel, NodeViewModel.HostId);
        Assert.Equal(host.Counts, host.CountsHead + host.CountsTail);
        Assert.Contains(" · USB4 routers: 1", host.CountsTail);
    }

    // #266: hovering a port box shows the port's connector and highlights the rows from the computer to it; leaving clears it.
    [Fact]
    public void HoveringAPortShowsItsConnectorAndHighlightsItsPath()
    {
        var viewModel = NewViewModel();
        viewModel.Load([new UsbNode("C1", UsbNodeKind.Controller, "Controller", [RootWithBuses("ROOT", Hub("HUB-USB2", Device("KEYBOARD")), Hub("HUB-USB3", Device("DISK")))])]);
        var keyboard = Item(viewModel, "KEYBOARD");

        viewModel.HoverPort(keyboard);

        Assert.Equal("HUB-USB2|port1", keyboard.HoverPortId);
        Assert.Equal("Port 1 (USB 2)", keyboard.PortHover!.Title);
        Assert.Contains(string.Format(CultureInfo.CurrentCulture, Strings.PortUsb2Pair, Strings.PortLinesInUse), keyboard.PortHover.Lines);
        Assert.Contains(Strings.PortNeverDetected, keyboard.PortHover.Lines);
        Assert.True(keyboard.IsOnHoveredPath);
        Assert.True(Item(viewModel, "HUB-USB2").IsOnHoveredPath);
        Assert.True(Group(viewModel, "C1")!.IsOnHoveredPath);
        Assert.Equal(StatusColors.HoveredPath, keyboard.RowTint);

        viewModel.HoverPort(null);
        Assert.False(keyboard.IsOnHoveredPath);
        Assert.False(Group(viewModel, "C1")!.IsOnHoveredPath);
    }

    // Owner 2026-12-22: the report is always the same as the app. Its rows are made from the app's own rows, so the names, the
    // tier text, the bars and the status words are the same ones, in the same order.
    [Fact]
    public void TheReportTreeIsTheAppsTreeRowForRow()
    {
        var viewModel = new MainViewModel(new ComputerIdentity(null, null));
        viewModel.Load([new UsbNode("C1", UsbNodeKind.Controller, "C1", [Hub("ROOT", Device("CAM") with { DeviceKind = UsbDeviceKind.Camera }, Device("KEYBOARD"))])]);
        var app = new List<NodeViewModel>();
        void Walk(NodeViewModel item)
        {
            app.Add(item);
            foreach (var (child, _) in item.WrittenChildren)
            {
                Walk(child);
            }
        }
        Walk(viewModel.Roots[0]);

        var report = viewModel.Report(DateTime.Now, null, null, "0").Tree;

        Assert.Equal(app.Count, report.Count);
        Assert.Equal(app.Select(item => item.WrittenText), report.Select(row => row.Text));
        Assert.Equal(app.Select(item => item.TierText), report.Select(row => row.Tier));
        Assert.Equal(app.Select(item => item.BarTier), report.Select(row => row.BarTier));
        Assert.Equal(app.Select(item => item.BarWithComputer), report.Select(row => row.BarWithComputer));
        Assert.Equal(app.Select(item => item.Label), report.Select(row => row.Status));
        Assert.All(report, row => Assert.Equal(app[0].BarLines, row.BarLines));
    }

    // #276: a reported camera has its symbol and a hover that says why; a kind selected by hand is marked as such, logged,
    // and can be removed.
    [Fact]
    public void ADeviceKindShowsItsSymbolAndCanBeSelectedByHand()
    {
        var log = new EventLog();
        var viewModel = new MainViewModel(new ComputerIdentity(null, null), log: log);
        viewModel.Load([new UsbNode("C1", UsbNodeKind.Controller, "C1", [Hub("ROOT", Device("CAM") with { DeviceKind = UsbDeviceKind.Camera },
            Device("MYSTERY") with { DeviceKind = UsbDeviceKind.Unknown })])]);
        var camera = Item(viewModel, "CAM");

        Assert.Equal("C", camera.KindSymbol);
        Assert.StartsWith("Camera Tier ", camera.DepthText, StringComparison.Ordinal);
        Assert.Equal("Camera", camera.KindBadge); // The small grey badge before the tier.
        Assert.StartsWith("Tier ", camera.TierText, StringComparison.Ordinal);
        Assert.StartsWith("Camera" + Environment.NewLine + Strings.KindCamera + Environment.NewLine + Strings.KindReported + Environment.NewLine + Strings.KindWhyStricter,
            camera.KindTip, StringComparison.Ordinal);
        Assert.Null(Item(viewModel, "MYSTERY").KindSymbol);

        viewModel.SelectKind("MYSTERY", UsbDeviceKind.Audio);
        var mystery = Item(viewModel, "MYSTERY");
        Assert.Equal("A✎", mystery.KindSymbol);
        Assert.Equal("Audio✎", mystery.KindBadge);
        Assert.True(mystery.KindByUser);
        Assert.Contains(Strings.KindSelectedByHand, mystery.KindTip);
        Assert.Contains(log.Entries, entry => entry.Text == "Device kind of MYSTERY selected by hand: audio");
        // The report row has the icons, without "✎" (#507). A kind picked by hand says no direction.
        Assert.Equal([KindGlyph.Sound], Assert.Single(viewModel.Report(DateTime.Now, null, null, "0").Tree, row => row.Text == mystery.Text).Icons);

        // "Neither" by hand has no kind symbol, but is still marked, so it can be seen and removed.
        viewModel.SelectKind("MYSTERY", UsbDeviceKind.Neither);
        Assert.Equal("✎", Item(viewModel, "MYSTERY").KindSymbol);
        Assert.Equal(Strings.KindNeither + Environment.NewLine + Strings.KindSelectedByHand, Item(viewModel, "MYSTERY").KindTip);
        Assert.Empty(Assert.Single(viewModel.Report(DateTime.Now, null, null, "0").Tree, row => row.Text == mystery.Text).Icons);

        viewModel.SelectKind("MYSTERY", null);
        Assert.Null(Item(viewModel, "MYSTERY").KindSymbol);
        Assert.False(Item(viewModel, "MYSTERY").KindByUser);
        Assert.Contains(log.Entries, entry => entry.Text == "Device kind of MYSTERY selected by hand removed");
    }

    // #369: the panel, the exported log and the report show the same groups, each system in exactly one.
    [Fact]
    public void TheResultsAreGroupedByOutcomeInThePanelTheLogAndTheReport()
    {
        var log = new EventLog();
        var database = DatabaseFolder.Load("Dell Inc.", "Latitude 7450", status: "verified", platformLimits: "max_tiers: 2");
        var viewModel = new MainViewModel(database, [], new ComputerIdentity("Dell Inc.", "Latitude 7450"), log: log);
        viewModel.Load(Desk);
        viewModel.Computers.Single().IsChecked = true;

        var systems = viewModel.OutcomeRows.Where(row => !row.IsQuiet).SelectMany(row => row.Systems.Split(", ")).ToList();
        Assert.Equal(systems.Distinct().Count(), systems.Count);
        Assert.Contains(viewModel.OutcomeRows, row => row.Title is "Within limits on:" or "Not within limits on:" || row.IsQuiet);
        Assert.Contains("Results by outcome", log.Export(), StringComparison.Ordinal);
        // The report and the export keep every group in full (#397), the same in both, title and systems in order.
        var report = viewModel.Report(new DateTime(2026, 11, 23, 18, 0, 0), null, null, "0.11.0");
        var titles = report.Outcomes.Where(line => !line.StartsWith(' ')).ToList();
        Assert.Equal(titles, log.Export().Split('\n').SkipWhile(line => line.Trim() != "Results by outcome").Skip(1)
            .TakeWhile(line => line.Trim().Length > 0).Select(line => line.TrimEnd('\r')).Where(line => !line.StartsWith(' ')));
        // The panel shows each group that is not "Not enough evidence on:" with the same systems, and the unknown ones as one line.
        Assert.Equal(titles.Where(line => !line.StartsWith("Not enough evidence on:", StringComparison.Ordinal)).Select(line => line[(line.IndexOf(':') + 2)..]),
            viewModel.OutcomeRows.Where(row => !row.IsQuiet).Select(row => row.Systems));
    }

    [Fact]
    public void ControllerAndHostCountsArePerBusWhenTheBusIsKnown()
    {
        var viewModel = NewViewModel();
        var root = RootWithBuses("ROOT", Hub("HUB-USB2", Hub("INNER", Device("KEYBOARD"))), Hub("HUB-USB3", Device("DISK")));

        viewModel.Load([new UsbNode("C1", UsbNodeKind.Controller, "Controller", [root])]);

        var expected = "Hubs: 3 (2+1), devices: 2, deepest tier: 4";
        Assert.Equal(expected, Item(viewModel, NodeViewModel.HostId).Counts);
        // The window shows "Hubs: 3 (2+1), devices: 2, deepest tier: 4": USB 2, USB 3 (#217, #298, #359); #370: on the host.
        var controller = Item(viewModel, NodeViewModel.HostId);
        Assert.Equal(("Hubs: 3 (", "2", "1", "), devices: 2, deepest tier: 4"),
            (controller.CountsHead, controller.CountsUsb2, controller.CountsUsb3, controller.CountsTail));
        Assert.Equal(expected + Environment.NewLine + Strings.CountsPerBusTip, controller.CountsTip);
        Assert.Equal("Hubs: 3 (2+1)", viewModel.BusCountsHubs);
        Assert.True(controller.HasCountsPerBus);
        Assert.True(Item(viewModel, "port|ROOT|port1").HasCountsPerBus); // A computer port has its own counts too.
    }

    [Fact]
    public void PerBusCountsAreMinimumsWhenAPortsBusIsUnknown()
    {
        var viewModel = NewViewModel();
        var root = RootWithBuses("ROOT", Hub("HUB-USB2", Device("KEYBOARD")), Hub("HUB-USB3", Device("DISK")));
        root = root with { Children = [.. root.Children, Port("ROOT", 3, Hub("UNKNOWN", Device("MOUSE")))] };

        viewModel.Load([new UsbNode("C1", UsbNodeKind.Controller, "Controller", [root])]);

        Assert.Equal("Hubs: at least 3 (1+1), devices: at least 3, deepest tier: at least 3", Item(viewModel, NodeViewModel.HostId).Counts);
    }

    [Fact]
    public void ABusWithNothingOnItAndAnEmptyControllerShowNoCounts()
    {
        // #217: only the buses in use are named, and an empty controller shows no counts at all.
        var viewModel = NewViewModel();
        var root = RootWithBuses("ROOT", Hub("HUB-USB2", Device("KEYBOARD")), Hub("HUB-USB3", (UsbNode?)null));
        root = root with { Children = [root.Children[0], root.Children[1] with { Children = [] }] };

        viewModel.Load([new UsbNode("C1", UsbNodeKind.Controller, "Controller", [root]), new UsbNode("C2", UsbNodeKind.Controller, "Empty", [Hub("ROOT2", (UsbNode?)null)])]);

        Assert.Equal("Hubs: 1 (1+0), devices: 1, deepest tier: 3", Item(viewModel, NodeViewModel.HostId).Counts);
        Assert.Null(Group(viewModel, "C2")); // #370: an empty controller has no row.
    }

    // #265: the side panel's table, one line per bus, for what the status field covers.
    private static string[] BusTable(MainViewModel viewModel) =>
        [.. viewModel.BusCountsRows.Select(row => Line(row.Bus, row.Hubs, row.DeepestTier))];

    private static string Line(string bus, string hubs, string deepestTier) => $"{bus}: {hubs}, {deepestTier}";

    private static string AtLeast(int number) => string.Format(CultureInfo.CurrentCulture, Strings.ReportAtLeast, number);

    [Fact]
    public void TheCountsTableShowsEachBusWithItsOwnHubsAndTier()
    {
        var viewModel = NewViewModel();
        // USB 2: HUB-USB2 tier 2, INNER tier 3, KEYBOARD tier 4. USB 3: HUB-USB3 tier 2, DISK tier 3.
        var root = RootWithBuses("ROOT", Hub("HUB-USB2", Hub("INNER", Device("KEYBOARD"))), Hub("HUB-USB3", Device("DISK")));

        viewModel.Load([new UsbNode("C1", UsbNodeKind.Controller, "Controller", [root])]);

        Assert.True(viewModel.HasBusCounts);
        Assert.Equal([Line(Strings.CountsBusUsb2, "2", "4"), Line(Strings.CountsBusUsb3, "1", "3")], BusTable(viewModel));
        // The row counter stays as it was.
        Assert.Equal("Hubs: 3 (2+1), devices: 2, deepest tier: 4", Item(viewModel, NodeViewModel.HostId).Counts);
    }

    [Fact]
    public void TheCountsTableCoversTheWholeComputerWhateverIsSelected()
    {
        var viewModel = NewViewModel();
        var first = RootWithBuses("ROOT", Hub("HUB-USB2", Hub("INNER", Device("KEYBOARD"))), Hub("HUB-USB3", Device("DISK")));
        // USB 2: A tier 2, CAMERA tier 3. USB 3: B, B2 and B3 on tiers 2 to 4, SSD tier 5.
        var second = RootWithBuses("ROOT2", Hub("A", Device("CAMERA")), Hub("B", Hub("B2", Hub("B3", Device("SSD")))));
        viewModel.Load([new UsbNode("C1", UsbNodeKind.Controller, "Controller", [first]), new UsbNode("C2", UsbNodeKind.Controller, "Controller 2", [second])]);

        // #399: one count for the whole computer, the same as the tree's header: the hubs of all controllers per bus,
        // and each bus's deepest tier on any controller, whatever is selected.
        string[] all = [Line(Strings.CountsBusUsb2, "3", "4"), Line(Strings.CountsBusUsb3, "4", "5")];
        viewModel.SelectedNode = Group(viewModel, "C1")!;
        Assert.Equal(all, BusTable(viewModel));

        viewModel.SelectedNode = Item(viewModel, "SSD");
        Assert.Equal(all, BusTable(viewModel));

        viewModel.SelectedNode = Item(viewModel, NodeViewModel.HostId);
        Assert.Equal(all, BusTable(viewModel));
    }

    [Fact]
    public void TheCountsTableSaysAtLeastWhenAPortsBusIsUnknown()
    {
        var viewModel = NewViewModel();
        var root = RootWithBuses("ROOT", Hub("HUB-USB2", Device("KEYBOARD")), Hub("HUB-USB3", Device("DISK")));
        root = root with { Children = [.. root.Children, Port("ROOT", 3, Hub("UNKNOWN", Device("MOUSE")))] };

        viewModel.Load([new UsbNode("C1", UsbNodeKind.Controller, "Controller", [root])]);

        // UNKNOWN and MOUSE are on neither bus, so each bus's numbers are minimums.
        Assert.Equal(
            [Line(Strings.CountsBusUsb2, AtLeast(1), AtLeast(3)), Line(Strings.CountsBusUsb3, AtLeast(1), AtLeast(3))],
            BusTable(viewModel));
    }

    [Fact]
    public void TheCountsTableSaysAtLeastWhenAHubCannotBeRead()
    {
        var viewModel = NewViewModel();
        var root = RootWithBuses("ROOT", Hub("HUB-USB2", Device("KEYBOARD")), new UsbNode("BAD", UsbNodeKind.Hub, "BAD", []));

        viewModel.Load([new UsbNode("C1", UsbNodeKind.Controller, "Controller", [root])]);

        Assert.Equal(
            [Line(Strings.CountsBusUsb2, AtLeast(1), AtLeast(3)), Line(Strings.CountsBusUsb3, AtLeast(1), AtLeast(2))],
            BusTable(viewModel));
    }

    [Fact]
    public void TheCountsTableHasOneCombinedLineWhenNoBusIsKnown()
    {
        var viewModel = NewViewModel();

        viewModel.Load(Desk);

        Assert.Equal([Line(Strings.CountsBusAll, "1", "3")], BusTable(viewModel));

        viewModel.Apply([new UsbChange(UsbChangeKind.Changed, "ROOT", Port("ROOT", 1, new UsbNode("HUB", UsbNodeKind.Hub, "HUB", []) { Problem = "Could not read the hub." }))]);

        Assert.Equal([Line(Strings.CountsBusAll, AtLeast(1), AtLeast(2))], BusTable(viewModel));
    }

    [Fact]
    public void ACableMarkRaisesTheTierAndHubsOfItsBusInTheCountsTable()
    {
        var viewModel = NewViewModel();
        var root = RootWithBuses("ROOT", Hub("HUB-USB2", Hub("INNER", Device("KEYBOARD"))), Hub("HUB-USB3", Device("DISK")));
        viewModel.Load([new UsbNode("C1", UsbNodeKind.Controller, "Controller", [root])]);

        Item(viewModel, "DISK").Mark = CableMark.OfHubs(2); // DISK: tier 5, and 2 more hubs on USB 3 (#307).

        Assert.Equal([Line(Strings.CountsBusUsb2, "2", "4"), Line(Strings.CountsBusUsb3, "3", "5")], BusTable(viewModel));

        Item(viewModel, "DISK").Mark = null;

        Assert.Equal([Line(Strings.CountsBusUsb2, "2", "4"), Line(Strings.CountsBusUsb3, "1", "3")], BusTable(viewModel));
    }

    [Fact]
    public void ABusWithNothingOnItShowsZerosAndAnEmptyControllerNoCountsTable()
    {
        var viewModel = NewViewModel();
        var root = RootWithBuses("ROOT", Hub("HUB-USB2", Device("KEYBOARD")), Hub("HUB-USB3", (UsbNode?)null));
        root = root with { Children = [root.Children[0], root.Children[1] with { Children = [] }] };
        viewModel.Load([new UsbNode("C1", UsbNodeKind.Controller, "Controller", [root]), new UsbNode("C2", UsbNodeKind.Controller, "Empty", [Hub("ROOT2", (UsbNode?)null)])]);

        Assert.Equal([Line(Strings.CountsBusUsb2, "1", "3"), Line(Strings.CountsBusUsb3, "0", "0")], BusTable(viewModel));
        // #370: the empty controller has no row, so it cannot be selected for a table of its own.
        Assert.Null(Group(viewModel, "C2"));
    }

    // #675: the hover on a hub named from the USB ID list is its full name, nothing more.
    [Fact]
    public void AListNamedHubsHoverShowsItsFullName()
    {
        var viewModel = NewViewModel();
        var named = Hub("DOCK", Device("KEYBOARD")) with
        {
            Name = "HUB Microchip USB 2.0",
            ListName = "Microchip Technology USB 2.0 Hub",
            SystemName = "Generic USB Hub",
        };
        viewModel.Load([new UsbNode("C1", UsbNodeKind.Controller, "Controller", [Hub("ROOT", named)])]);

        var tip = Item(viewModel, "DOCK").RowTip;
        Assert.Contains("Microchip Technology USB 2.0 Hub", tip);
        Assert.DoesNotContain("Generic USB Hub", tip);
        Assert.DoesNotContain("Named from", tip);
    }

    [Fact]
    public void EachHubAndDeviceSaysItsTierAndTheHubsInFront()
    {
        var viewModel = NewViewModel();
        // #307: 0, 1 and 2 hubs in front, as information only.
        viewModel.Load([new UsbNode("C1", UsbNodeKind.Controller, "Controller", [Hub("ROOT", Hub("DOCK", Hub("MONITOR", Device("KEYBOARD"))))])]);

        Assert.Equal("Tier 2", Item(viewModel, "DOCK").DepthText);
        Assert.Equal("Tier 3, 1 hub in front", Item(viewModel, "MONITOR").DepthText);
        Assert.Equal("Tier 4, 2 hubs in front", Item(viewModel, "KEYBOARD").DepthText);
        // The row's tooltip says the same (#264).
        Assert.Contains("Tier 4, 2 hubs in front", Item(viewModel, "KEYBOARD").RowTip);
        Assert.Null(Group(viewModel, "C1")!.DepthText);
        Assert.Null(Item(viewModel, "ROOT|port1").DepthText);

        // A marked hub is in front too; marked tiers are not hubs.
        Item(viewModel, "MONITOR").Mark = CableMark.OfHubs(2);
        Assert.Equal("Tier 5, 3 hubs in front", Item(viewModel, "MONITOR").DepthText);
        Assert.Equal("Tier 6, 4 hubs in front", Item(viewModel, "KEYBOARD").DepthText);
        Item(viewModel, "MONITOR").Mark = CableMark.OfTiers(2);
        Assert.Equal("Tier 5, 1 hub in front", Item(viewModel, "MONITOR").DepthText);
        Assert.DoesNotContain(All(viewModel.Roots), item => item.DepthText?.Contains("hop", StringComparison.OrdinalIgnoreCase) == true);
    }

    // #307: a short list, hubs first, then tiers.
    [Fact]
    public void TheMarkMenuListsNoneThenHubsThenTiers()
    {
        Assert.Equal(["None", "+1 Hub", "+2 Hub (active extender)", "+3 Hub", "+1 Tier", "+2 Tier"], NodeViewModel.MarkChoices);
    }

    // #307: each menu choice sets its mark and badge, and the menu shows it as chosen.
    [Theory]
    [InlineData(1, 1, 1, "+1 Hub")]
    [InlineData(2, 2, 2, "+2 Hub")]
    [InlineData(3, 3, 3, "+3 Hub")]
    [InlineData(4, 0, 1, "+1 Tier")]
    [InlineData(5, 0, 2, "+2 Tier")]
    public void EachMenuChoiceMarksTheLineWithItsBadge(int index, int hubs, int tiers, string badge)
    {
        var viewModel = NewViewModel();
        viewModel.Load(Desk);
        var hub = Item(viewModel, "HUB");

        hub.MarkIndex = index;

        Assert.Equal(new CableMark(hubs, tiers), hub.Mark);
        Assert.Equal(index, hub.MarkIndex);
        Assert.Equal(badge, hub.MarkBadge);
        Assert.Equal($"Hubs: {1 + hubs}, devices: 2, deepest tier: {3 + tiers}", Item(viewModel, NodeViewModel.HostId).Counts);

        hub.MarkIndex = 0;

        Assert.Null(hub.Mark);
        Assert.Null(hub.MarkBadge);
    }

    // #331: the mark menu's length and bus fields mark the line as an active cable.
    [Fact]
    public void TheCableFieldsMarkAnActiveCableWithItsLengthAndBus()
    {
        var viewModel = NewViewModel();
        viewModel.Load(Desk);
        var hub = Item(viewModel, "HUB");

        hub.CableMetres = 10;
        hub.CableBusIndex = 1;
        hub.SetCable.Execute(null);

        // #372: an active copper cable by default; on a computer port, the host cable.
        Assert.Equal(CableMark.ActiveCable(10, UsbBus.Usb3) with { Kind = "active_copper", Host = true }, hub.Mark);
        Assert.Equal(-1, hub.MarkIndex);
        Assert.Equal("10 m USB 3 active copper cable", hub.MarkBadge);
        Assert.Equal("10 m", hub.MarkShort); // #538: the window says the length; the hover and the exports say the rest.
    }

    // #307: a mark that is none of the choices, from a hand-edited setup.json, selects no entry and stays.
    [Fact]
    public void AMarkThatIsNoChoiceSelectsNoEntry()
    {
        var viewModel = NewViewModel();
        viewModel.Load(Desk);
        var hub = Item(viewModel, "HUB");

        hub.Mark = CableMark.OfTiers(5);
        hub.MarkIndex = -1;

        Assert.Equal(-1, hub.MarkIndex);
        Assert.Equal(CableMark.OfTiers(5), hub.Mark);
    }

    // #307: every connected device once; hubs, both halves of a USB 3 hub included, are no devices.
    [Fact]
    public void TheDeviceCountLeavesOutHubs()
    {
        var viewModel = NewViewModel();
        var root = RootWithBuses("ROOT", Hub("HUB-USB2", Device("KEYBOARD"), Device("MOUSE")), Hub("HUB-USB3", Device("DISK")));

        viewModel.Load([new UsbNode("C1", UsbNodeKind.Controller, "Controller", [root])]);

        Assert.Equal("Hubs: 2 (1+1), devices: 3, deepest tier: 3", Item(viewModel, NodeViewModel.HostId).Counts);
        Assert.Equal("Devices: 3", viewModel.BusCountsDevices);
    }

    [Fact]
    public void ControllerCountsAreMinimumsWhenAHubCannotBeRead()
    {
        var viewModel = NewViewModel();
        viewModel.Load(Desk);

        viewModel.Apply([new UsbChange(UsbChangeKind.Changed, "ROOT", Port("ROOT", 1, new UsbNode("HUB", UsbNodeKind.Hub, "HUB", []) { Problem = "Could not read the hub." }))]);

        Assert.Equal("Hubs: at least 1, devices: at least 1, deepest tier: at least 2", Item(viewModel, NodeViewModel.HostId).Counts);
    }

    [Fact]
    public void OneChangeTouchesOnlyItsBranchAndKeepsViewState()
    {
        var viewModel = NewViewModel();
        viewModel.Load(Desk);
        var before = All(viewModel.Roots).ToDictionary(item => item.Id);
        viewModel.SelectedNode = Item(viewModel, "MOUSE");
        var notified = new HashSet<string>();
        foreach (var item in before.Values)
        {
            ((INotifyPropertyChanged)item).PropertyChanged += (_, _) => notified.Add(item.Id);
            item.Children.CollectionChanged += (_, _) => notified.Add(item.Id);
        }

        viewModel.Apply([new UsbChange(UsbChangeKind.Added, "HUB", Port("HUB", 2, Device("STICK")))]);

        // The new port, the lines of the sibling branch it now continues past, and the device counts of the host (#307) and
        // of the computer port it is behind.
        Assert.Equal(["host", "HUB", "HUB|port1", "KEYBOARD", "port|ROOT|port1"], notified.Order());
        Assert.All(before, entry => Assert.Same(entry.Value, Item(viewModel, entry.Key)));
        Assert.Same(before["MOUSE"], viewModel.SelectedNode);
        Assert.Equal("STICK", Item(viewModel, "STICK").Text);
    }

    // A hub that is unplugged shows every device that was behind it, each disconnected, not only the hub.
    [Fact]
    public void AnUnpluggedHubShowsItsDisconnectedDevices()
    {
        var viewModel = NewViewModel();
        viewModel.Load(Desk);

        viewModel.Apply([new UsbChange(UsbChangeKind.Removed, "ROOT", Port("ROOT", 1, null))]);

        Assert.True(Item(viewModel, "HUB").IsDisconnected);
        var keyboard = Item(viewModel, "KEYBOARD");
        Assert.True(keyboard.IsDisconnected);
        Assert.Equal("KEYBOARD (disconnected)", keyboard.Text);
    }

    // Linus's Mac, 2026-12-26: what left a hub before the hub itself did is still shown under it.
    [Fact]
    public void WhatLeftAHubBeforeTheHubDidIsStillShownUnderIt()
    {
        var viewModel = NewViewModel();
        viewModel.Load(Desk);

        viewModel.Apply([new UsbChange(UsbChangeKind.Removed, "HUB", Port("HUB", 1, null))]);
        viewModel.Apply([new UsbChange(UsbChangeKind.Removed, "ROOT", Port("ROOT", 1, null))]);

        Assert.True(Item(viewModel, "HUB").IsDisconnected);
        Assert.True(Item(viewModel, "KEYBOARD").IsDisconnected);
    }

    [Fact]
    public void UnpluggedDeviceStaysRedAtItsPortUntilCleared()
    {
        var viewModel = NewViewModel();
        viewModel.Load(Desk);

        viewModel.Apply([new UsbChange(UsbChangeKind.Removed, "ROOT", Port("ROOT", 2, null))]);

        var mouse = Item(viewModel, "MOUSE");
        Assert.True(mouse.IsDisconnected);
        Assert.Equal(ConnectionStatus.Red, mouse.Status);
        Assert.Equal("MOUSE (disconnected)", mouse.Text);
        var disconnected = Assert.Single(viewModel.Disconnected);

        disconnected.Clear.Execute(null);

        Assert.Null(Find(viewModel.Roots, "MOUSE"));
        Assert.Empty(viewModel.Disconnected);
    }

    [Fact]
    public void ClearAllClearsEveryMissingAndReconnectedDevice()
    {
        var viewModel = NewViewModel();
        viewModel.Load(Desk);
        viewModel.Apply([new UsbChange(UsbChangeKind.Removed, "ROOT", Port("ROOT", 2, null))]);
        viewModel.Apply([new UsbChange(UsbChangeKind.Added, "ROOT", Port("ROOT", 2, Device("MOUSE")))]);
        viewModel.Apply([new UsbChange(UsbChangeKind.Removed, "HUB", Port("HUB", 1, null))]);
        Assert.Equal(2, viewModel.Disconnected.Count);

        viewModel.ClearAllDisconnected.Execute(null);

        Assert.Empty(viewModel.Disconnected);
        Assert.Null(Find(viewModel.Roots, "KEYBOARD"));
        Assert.False(Item(viewModel, "MOUSE").IsDisconnected);
    }

    [Fact]
    public void DeviceThatReturnsIsOrangeReconnectedWithItsTimeAndListedUntilCleared()
    {
        var viewModel = NewViewModel();
        viewModel.Load(Desk);
        viewModel.Apply([new UsbChange(UsbChangeKind.Removed, "ROOT", Port("ROOT", 2, null))]);

        viewModel.Apply([new UsbChange(UsbChangeKind.Added, "ROOT", Port("ROOT", 2, Device("MOUSE")))]);

        var mouse = Item(viewModel, "MOUSE");
        Assert.False(mouse.IsDisconnected);
        Assert.Equal(ConnectionStatus.Orange, mouse.Status); // #543: was purple.
        Assert.Equal(Strings.WordReconnected, mouse.StatusWord);
        var reconnected = Assert.Single(viewModel.Disconnected);
        Assert.Matches(@"^MOUSE, reconnected on Port 2 of ROOT at \S+", reconnected.Text);
        Assert.Contains(viewModel.Findings, finding => finding.Message == "Disconnected and reconnected during this session.");

        reconnected.Clear.Execute(null);

        Assert.Equal(ConnectionStatus.Grey, Item(viewModel, "MOUSE").Status); // No profile checked.
        Assert.Empty(viewModel.Disconnected);
    }

    [Fact]
    public void ShortDropReportedAsReconnectIsOrangeAndListedUntilCleared()
    {
        var viewModel = NewViewModel();
        viewModel.Load(Desk);

        // Removed and added again within one batch: the tree is unchanged.
        viewModel.Apply([new UsbChange(UsbChangeKind.Reconnected, "ROOT", Port("ROOT", 2, Device("MOUSE")))]);

        Assert.Equal(ConnectionStatus.Orange, Item(viewModel, "MOUSE").Status);
        var reconnected = Assert.Single(viewModel.Disconnected);
        Assert.StartsWith("MOUSE, reconnected on Port 2 of ROOT at ", reconnected.Text, StringComparison.Ordinal);

        reconnected.Clear.Execute(null);

        Assert.Equal(ConnectionStatus.Grey, Item(viewModel, "MOUSE").Status);
        Assert.Empty(viewModel.Disconnected);
    }

    [Fact]
    public void ProblemIsShownInTheItemText()
    {
        var viewModel = NewViewModel();
        viewModel.Load(Desk);

        viewModel.Apply([new UsbChange(UsbChangeKind.Changed, "ROOT", Port("ROOT", 2, Device("MOUSE") with { Problem = "code 43" }))]);

        Assert.Equal("MOUSE: code 43", Item(viewModel, "MOUSE").Text);
        Assert.Equal(ConnectionStatus.Purple, Item(viewModel, "MOUSE").Status);
    }

    private static readonly string Latitude = $"Dell Inc. Latitude 7450 ({ComputerProfileId.From("Dell Inc.", "Latitude 7450")})";

    // #538: the window says brand and model; exports keep Latitude.
    private const string LatitudeShort = "Dell Latitude 7450";

    [Fact]
    public void MarkingAConnectionAddsTiersAndHubsBehindItAndReEvaluates()
    {
        var viewModel = TwoProfiles();
        viewModel.Computers.Single().IsChecked = true; // max_tiers 7; the keyboard is on tier 3.
        Assert.Equal(ConnectionStatus.Green, Item(viewModel, "KEYBOARD").Status);
        var hub = Item(viewModel, "HUB"); // The line from ROOT|port1 to HUB.
        Assert.True(hub.CanMark);
        Assert.False(hub.IsUserMarked);
        Assert.Null(hub.MarkBadge);

        hub.Mark = CableMark.OfTiers(5);

        Assert.Equal(ConnectionStatus.Purple, Item(viewModel, "KEYBOARD").Status); // Tier 8.
        Assert.Equal(ConnectionStatus.Green, Item(viewModel, "MOUSE").Status);
        Assert.Equal(CableMark.OfTiers(5), Item(viewModel, "HUB").Mark);
        Assert.True(Item(viewModel, "HUB").IsUserMarked);
        Assert.Equal("+5 Tier", Item(viewModel, "HUB").MarkBadge);
        Assert.False(Item(viewModel, "MOUSE").IsUserMarked);
        Assert.Equal("Port 1", Item(viewModel, "ROOT|port1").Text); // The mark is on the line, not on the port.
        Assert.Equal("Hubs: 1, devices: 2, deepest tier: 8", Item(viewModel, NodeViewModel.HostId).Counts);

        viewModel.Apply([]); // The mark lasts while the app runs.
        Assert.Equal(ConnectionStatus.Purple, Item(viewModel, "KEYBOARD").Status);
        Assert.True(Item(viewModel, "HUB").IsUserMarked);

        Item(viewModel, "HUB").Mark = null;
        Assert.Equal(ConnectionStatus.Green, Item(viewModel, "KEYBOARD").Status);
        Assert.False(Item(viewModel, "HUB").IsUserMarked);
        Assert.Null(Item(viewModel, "HUB").MarkBadge);
        Assert.Equal("Hubs: 1, devices: 2, deepest tier: 3", Item(viewModel, NodeViewModel.HostId).Counts);
    }

    [Fact]
    public void OnlyConnectionsFromAPortCanBeMarked()
    {
        var viewModel = NewViewModel();
        viewModel.Load(Desk);
        viewModel.Apply([new UsbChange(UsbChangeKind.Removed, "ROOT", Port("ROOT", 2, null))]); // MOUSE is disconnected.

        Assert.Equal(["HUB", "KEYBOARD"], All(viewModel.Roots).Where(item => item.CanMark).Select(item => item.Id));
        var mouse = Item(viewModel, "MOUSE");
        mouse.Mark = CableMark.OfHubs(2); // Ignored: nothing is behind a disconnected device's port now.
        Assert.Null(mouse.Mark);
        Assert.False(mouse.IsUserMarked);
    }

    // Platform "os-p" allows no hub in front of a device (max_tiers: 2), so the keyboard behind HUB (tier 3) is above its
    // maximum; computer "c" allows it.
    private static MainViewModel TwoProfiles()
    {
        var database = DatabaseFolder.Load("Dell Inc.", "Latitude 7450", status: "verified", platformLimits: "max_tiers: 2");
        var viewModel = new MainViewModel(database, [], new ComputerIdentity("Dell Inc.", "Latitude 7450"));
        viewModel.Load(Desk);
        return viewModel;
    }

    [Fact]
    public void NoComputerIsCheckedAtStartEvenForAnExactMatch()
    {
        var viewModel = TwoProfiles();

        Assert.Equal(["os-computer", "os-p"], viewModel.OperatingSystems.Select(option => option.Profile.Id).Order());
        Assert.Equal([ComputerProfileId.From("Dell Inc.", "Latitude 7450")], viewModel.Computers.Select(option => option.Profile.Id));
        Assert.All(viewModel.OperatingSystems.Concat(viewModel.Computers), option => Assert.False(option.IsChecked));
        Assert.Empty(viewModel.StatusRows);
        Assert.True(viewModel.NothingChecked);
        Assert.Equal(ConnectionStatus.Grey, Item(viewModel, "KEYBOARD").Status);
    }

    // An AMD Windows computer whose platform profile allows no hub (max_tiers: 2): the keyboard behind HUB is unstable.
    private static MainViewModel OnWindowsAmd(string? detectedPlatform)
    {
        var database = DatabaseFolder.Load("Dell Inc.", "Latitude 7450", status: "verified", platformLimits: "max_tiers: 2", platform: "windows-amd");
        var viewModel = new MainViewModel(database, [], new ComputerIdentity("Dell Inc.", "Latitude 7450", Platform: detectedPlatform));
        viewModel.Load(Desk);
        return viewModel;
    }

    [Fact]
    public void TheDetectedOperatingSystemIsCheckedAtStartAndJudgesTheLines()
    {
        var viewModel = OnWindowsAmd("windows-amd");

        Assert.True(viewModel.OperatingSystems.Platform().IsChecked);
        Assert.False(viewModel.Computers.Single().IsChecked); // Computer profiles are never checked automatically.
        Assert.Equal(["windows amd"], viewModel.StatusRows.Select(row => row.Label));
        Assert.Equal(ConnectionStatus.Purple, Item(viewModel, "KEYBOARD").Status);
    }

    [Fact]
    public void UncheckingTheDetectedOperatingSystemTurnsTheLinesGrey()
    {
        var viewModel = OnWindowsAmd("windows-amd");

        viewModel.OperatingSystems.Platform().IsChecked = false;

        Assert.Equal(ConnectionStatus.Grey, Item(viewModel, "KEYBOARD").Status);
        Assert.True(viewModel.NothingChecked);
    }

    [Theory]
    [InlineData("windows-amd", "windows-intel")]
    [InlineData("windows-amd", "macos-apple-silicon")]
    [InlineData("windows-amd", null)]
    [InlineData("windows-intel", "windows-amd")]
    [InlineData("windows-intel", "macos-apple-silicon")]
    [InlineData("windows-intel", null)]
    [InlineData("macos-apple-silicon", "windows-intel")]
    [InlineData("macos-apple-silicon", "windows-amd")]
    [InlineData("macos-apple-silicon", "linux-intel")]
    [InlineData("macos-apple-silicon", null)]
    public void WindowsAndMacSystemsAreAlwaysCheckedAtStart(string platform, string? detectedPlatform)
    {
        var database = DatabaseFolder.Load("Dell Inc.", "Latitude 7450", status: "verified", platformLimits: "max_tiers: 2", platform: platform);
        var viewModel = new MainViewModel(database, [], new ComputerIdentity("Dell Inc.", "Latitude 7450", Platform: detectedPlatform));
        viewModel.Load(Desk);

        Assert.True(viewModel.OperatingSystems.Platform().IsChecked);
        Assert.Equal(ConnectionStatus.Purple, Item(viewModel, "KEYBOARD").Status);
    }

    [Theory]
    [InlineData("windows-amd")]
    [InlineData(null)]
    public void NothingIsCheckedAtStartWhenNoPlatformProfileMatches(string? detectedPlatform)
    {
        var database = DatabaseFolder.Load("Dell Inc.", "Latitude 7450", status: "verified", platformLimits: "max_tiers: 2");
        var viewModel = new MainViewModel(database, [], new ComputerIdentity("Dell Inc.", "Latitude 7450", Platform: detectedPlatform));
        viewModel.Load(Desk);

        Assert.All(viewModel.OperatingSystems.Concat(viewModel.Computers), option => Assert.False(option.IsChecked));
        Assert.True(viewModel.NothingChecked);
        Assert.Equal(ConnectionStatus.Grey, Item(viewModel, "KEYBOARD").Status);
    }

    [Fact]
    public void ThisComputerCanBeLeftOutSoTheResultsAreGeneral()
    {
        var viewModel = OnWindowsAmd("windows-amd");
        Assert.False(viewModel.IncludeThisComputer); // Off at every start, on every platform.
        Assert.Null(viewModel.ThisComputerRow);
        viewModel.IncludeThisComputer = true;
        Assert.NotNull(viewModel.ThisComputerRow);

        viewModel.IncludeThisComputer = false;

        Assert.Null(viewModel.ThisComputerRow);
        Assert.Equal(["windows amd"], viewModel.StatusRows.Select(row => row.Label));
        Assert.Equal(ConnectionStatus.Purple, Item(viewModel, "KEYBOARD").Status);
    }

    [Fact]
    public void ProfilesAreLabelledByIdOrManufacturerAndModel()
    {
        var viewModel = TwoProfiles();

        Assert.Equal("os-p", viewModel.OperatingSystems.Platform().Label);
        Assert.Equal(Latitude, viewModel.Computers.Single().Label);
    }

    [Fact]
    public void ComputerWithNameIsLabelledByNameThenManufacturerAndModel()
    {
        var database = DatabaseFolder.Load("Apple Inc.", "Mac17,5", status: "verified", name: "MacBook Neo");
        var viewModel = new MainViewModel(database, [], new ComputerIdentity("Apple Inc.", "Mac17,5"));

        Assert.Equal("MacBook Neo (Apple Inc. Mac17,5)", viewModel.Computers.Single().Label);
    }

    [Fact]
    public void CheckingTwoProfilesColoursLinesByTheWorstAndListsBoth()
    {
        var viewModel = TwoProfiles();

        viewModel.Computers.Single().IsChecked = true;

        Assert.Equal(ConnectionStatus.Green, Item(viewModel, "KEYBOARD").Status);
        var computer = Assert.Single(viewModel.StatusRows);
        Assert.Equal((LatitudeShort, "within limits", StatusColors.Hex(ConnectionStatus.Green)), (computer.Label, computer.Word, computer.Color));
        Assert.Empty(computer.Details); // Owner decision in #263: a stable profile says only "stable".
        Assert.False(viewModel.NothingChecked);

        viewModel.OperatingSystems.Platform().IsChecked = true;

        Assert.Equal(ConnectionStatus.Purple, Item(viewModel, "KEYBOARD").Status);
        Assert.Equal(ConnectionStatus.Green, Item(viewModel, "MOUSE").Status); // In the root hub: tier 2.
        Assert.Equal(StatusColors.Hex(ConnectionStatus.Purple), viewModel.OverallColor);
        Assert.Equal(
            [("os p", "exceeds limit", StatusColors.Hex(ConnectionStatus.Purple)), (LatitudeShort, "within limits", StatusColors.Hex(ConnectionStatus.Green))],
            viewModel.StatusRows.Select(row => (row.Label, row.Word, row.Color)));
        Assert.Equal(["Deepest tier: 3, limit 2 (exceeded)"], viewModel.StatusRows[0].Details);
        Assert.Empty(viewModel.StatusRows[1].Details);
    }

    // Owner decision in #263: the status field lists only what is exceeded. "os-p" knows only max_tiers, so its unknown hub
    // and display limits add no line.
    [Fact]
    public void AProfileWithOneExceededLimitHasExactlyThatLineAndUnknownLimitsAddNone()
    {
        var viewModel = TwoProfiles();

        viewModel.OperatingSystems.Platform().IsChecked = true;

        var row = Assert.Single(viewModel.StatusRows);
        Assert.Equal("exceeds limit", row.Word);
        Assert.Equal(["Deepest tier: 3, limit 2 (exceeded)"], row.Details);
    }

    [Fact]
    public void ExceededRecommendedTiersMakeAProfilePotentiallyUnstable()
    {
        var database = DatabaseFolder.Load("Dell Inc.", "Latitude 7450", status: "verified", platformLimits: "recommended_tiers: 2");
        var viewModel = new MainViewModel(database, [], new ComputerIdentity("Dell Inc.", "Latitude 7450"));
        viewModel.Load(Desk);

        viewModel.OperatingSystems.Platform().IsChecked = true; // USB-Helper: tiers.recommended 2 for its chip.

        var row = Assert.Single(viewModel.StatusRows);
        Assert.Equal("above recommendation", row.Word);
        Assert.Equal(ConnectionStatus.Orange, Item(viewModel, "KEYBOARD").Status);
    }

    // #310: a guide that counts the chain lists an exceeded chain; its tiers are not judged.
    [Fact]
    public void AnExceededChainIsListed()
    {
        var database = DatabaseFolder.Load("Dell Inc.", "Latitude 7450", status: "verified", platformLimits: "max_chain: 0\n  max_tiers: 2", count: "[chain]");
        var viewModel = new MainViewModel(database, [], new ComputerIdentity("Dell Inc.", "Latitude 7450"));
        viewModel.Load(Desk);

        viewModel.OperatingSystems.Platform().IsChecked = true;

        var row = Assert.Single(viewModel.StatusRows);
        Assert.Equal("exceeds limit", row.Word);
        Assert.Equal(["Hubs in a chain: 1, limit 0 (exceeded)"], row.Details);
        Assert.Equal(ConnectionStatus.Purple, Item(viewModel, "KEYBOARD").Status);
    }

    [Fact]
    public void OnlyTheExceededMaximumIsListedWhenTheRecommendationIsExceededToo()
    {
        var database = DatabaseFolder.Load("Dell Inc.", "Latitude 7450", status: "verified", platformLimits: "recommended_tiers: 2\n  max_tiers: 2");
        var viewModel = new MainViewModel(database, [], new ComputerIdentity("Dell Inc.", "Latitude 7450"));
        viewModel.Load(Desk);

        viewModel.OperatingSystems.Platform().IsChecked = true;

        var row = Assert.Single(viewModel.StatusRows);
        Assert.Equal("exceeds limit", row.Word);
        Assert.Equal(["Deepest tier: 3, limit 2 (exceeded)"], row.Details);
    }

    [Fact]
    public void UncheckingUpdatesLinesAndRows()
    {
        var viewModel = TwoProfiles();
        viewModel.OperatingSystems.Platform().IsChecked = true;
        viewModel.Computers.Single().IsChecked = true;

        viewModel.OperatingSystems.Platform().IsChecked = false;

        Assert.Equal(ConnectionStatus.Green, Item(viewModel, "KEYBOARD").Status);
        Assert.Equal([LatitudeShort], viewModel.StatusRows.Select(row => row.Label));

        viewModel.Computers.Single().IsChecked = false;

        Assert.Equal(ConnectionStatus.Grey, Item(viewModel, "KEYBOARD").Status);
        Assert.Empty(viewModel.StatusRows);
        Assert.True(viewModel.NothingChecked);
    }

    [Fact]
    public void WithSeveralProfilesCheckedOnlyTheStrictestListsFindingsAndDetectedFactsAreListedOnce()
    {
        var viewModel = TwoProfiles(); // "p" (max_tiers 2) is stricter than the computer (max_tiers 7).
        viewModel.Apply([new UsbChange(UsbChangeKind.Changed, "ROOT", Port("ROOT", 2, Device("MOUSE") with { Problem = "code 43" }))]);
        viewModel.OperatingSystems.Platform().IsChecked = true;
        viewModel.Computers.Single().IsChecked = true;

        Assert.Single(viewModel.Findings, finding => finding.Message == "code 43" && finding.Header == "Detected · MOUSE");
        Assert.Contains(viewModel.Findings, finding => finding.Header == "os p · Predicted · KEYBOARD");
        Assert.DoesNotContain(viewModel.Findings, finding => finding.Header.StartsWith(LatitudeShort, StringComparison.Ordinal));
        Assert.Equal(["os p", LatitudeShort], viewModel.StatusRows.Select(row => row.Label)); // The status field still lists both.
        Assert.Equal(ConnectionStatus.Purple, Item(viewModel, "KEYBOARD").Status);
    }

    [Fact]
    public void WithOneProfileCheckedItsFindingsDoNotNameIt()
    {
        var viewModel = TwoProfiles();

        viewModel.OperatingSystems.Platform().IsChecked = true;

        Assert.Contains(viewModel.Findings, finding => finding.Header == "Predicted · KEYBOARD");
        Assert.DoesNotContain(viewModel.Findings, finding => finding.Header.StartsWith("os p ·", StringComparison.Ordinal));
    }

    // Owner decision in #85 (#88): the findings list shows only real findings; the rest stay in the log.
    private static bool IsReal(FindingItem finding) =>
        !finding.Header.StartsWith(Strings.KindUnknown, StringComparison.Ordinal)
        && !finding.Header.StartsWith(Strings.KindVerifiedDatabaseFact, StringComparison.Ordinal);

    [Fact]
    public void UnknownLimitsShowNoFindingsWhileEverythingIsWithinTheKnownLimits()
    {
        var log = new EventLog();
        // Only max_tiers is known; the hub limits and the display count are unknown.
        var database = DatabaseFolder.Load("Dell Inc.", "Latitude 7450", status: "verified", platformLimits: "max_tiers: 7");
        var viewModel = new MainViewModel(database, [], new ComputerIdentity("Dell Inc.", "Latitude 7450"), log: log);
        viewModel.Load(Desk);

        viewModel.OperatingSystems.Platform().IsChecked = true;

        Assert.Empty(viewModel.Findings);
        Assert.Equal(ConnectionStatus.Green, Item(viewModel, "KEYBOARD").Status);
        Assert.Contains(log.Entries, entry => entry.Text.StartsWith("Finding (os-p, unknown): This computer: limits.max_hubs is unknown", StringComparison.Ordinal));
        Assert.Contains(log.Entries, entry => entry.Text == "Finding (os-p, unknown): This computer: The number of external displays is not known.");
        Assert.Contains(log.Entries, entry => entry.Text.StartsWith("Finding (os-p, database): This computer: limits.max_tiers = 7", StringComparison.Ordinal));
    }

    [Fact]
    public void WithoutAProfileOnlyRealFindingsAreShown()
    {
        var viewModel = NewViewModel(); // Nothing checked: every limit is unknown.

        viewModel.Load(Desk);

        Assert.Empty(viewModel.Findings);
    }

    [Fact]
    public void AnExceededLimitAnErrorAndADisconnectAreStillShown()
    {
        var log = new EventLog();
        var database = DatabaseFolder.Load("Dell Inc.", "Latitude 7450", status: "verified", platformLimits: "max_tiers: 2");
        var viewModel = new MainViewModel(database, [], new ComputerIdentity("Dell Inc.", "Latitude 7450"), () => External(3), log);
        viewModel.Load(Desk);
        viewModel.OperatingSystems.Platform().IsChecked = true;

        viewModel.Apply([
            new UsbChange(UsbChangeKind.Changed, "ROOT", Port("ROOT", 1, Hub("HUB", Device("KEYBOARD") with { Problem = "code 43" }, null))),
            new UsbChange(UsbChangeKind.Removed, "ROOT", Port("ROOT", 2, null)),
        ]);

        Assert.Contains(viewModel.Findings, finding => finding.Header == "Predicted · KEYBOARD");
        Assert.Contains(viewModel.Findings, finding => finding.Header == "Detected · KEYBOARD" && finding.Message == "code 43");
        Assert.Contains(viewModel.Findings, finding => finding.Header == "Detected · MOUSE" && finding.Message.StartsWith("Disconnected", StringComparison.Ordinal));
        // #543: the OS error is purple "fault observed", over the exceeded tier; the predicted limit and the observed fault
        // have different words in the findings.
        Assert.Equal(Strings.WordFaultObserved, Item(viewModel, "KEYBOARD").StatusWord);
        Assert.Equal(Strings.WordMissing, Item(viewModel, "MOUSE").StatusWord);
        Assert.NotEqual(Strings.KindDetectedFact, Strings.KindPredictedRisk);
        Assert.All(viewModel.Findings, finding => Assert.True(IsReal(finding), finding.Header));
        // An active display count is a detected fact but not a problem.
        Assert.DoesNotContain(viewModel.Findings, finding => finding.Message.Contains("external displays are active", StringComparison.Ordinal));
        Assert.Contains(log.Entries, entry => entry.Text.StartsWith("Finding (os-p, unknown): This computer: limits.max_hubs is unknown", StringComparison.Ordinal));
    }

    [Theory]
    // #543: the owner's words.
    [InlineData(StatusLabel.WithinLimits, "within limits")]
    [InlineData(StatusLabel.AboveRecommendation, "above recommendation")]
    [InlineData(StatusLabel.Reconnected, "reconnected")]
    [InlineData(StatusLabel.ExceedsLimit, "exceeds limit")]
    [InlineData(StatusLabel.FaultObserved, "fault observed")]
    [InlineData(StatusLabel.Missing, "missing")]
    [InlineData(StatusLabel.NotEnoughEvidence, "not enough evidence")]
    public void EachResultHasItsWord(StatusLabel label, string word)
    {
        Assert.Equal(word, StatusColors.Word(label));
        // The closed status rail shows the sentence up to its colon: the same word, with its capital (owner 2026-12-26).
        Assert.StartsWith(char.ToUpperInvariant(word[0]) + word[1..] + ":", StatusColors.Text(label), StringComparison.Ordinal);
    }

    [Fact]
    public void DisplayCountIsReadOnEveryRefreshAndShownWhenExceeded()
    {
        var database = DatabaseFolder.Load("Dell Inc.", "Latitude 7450", status: "verified");
        var displays = 1;
        var viewModel = new MainViewModel(database, [], new ComputerIdentity("Dell Inc.", "Latitude 7450"), () => External(displays));
        viewModel.Load(Desk);
        viewModel.Computers.Single().IsChecked = true;

        Assert.Empty(viewModel.StatusRows.Single().Details);

        displays = 3;
        viewModel.Apply([new UsbChange(UsbChangeKind.Removed, "ROOT", Port("ROOT", 2, null))]);

        Assert.Equal(["External displays: 3, limit 2 (exceeded)"], viewModel.StatusRows.Single().Details);
    }

    [Fact]
    public void UnknownDisplayCountAddsNoLine()
    {
        var viewModel = TwoProfiles();
        viewModel.OperatingSystems.Platform().IsChecked = true;

        Assert.DoesNotContain(viewModel.StatusRows.Single().Details, line => line.StartsWith("External displays", StringComparison.Ordinal));
    }

    // Laptop: root port 1 is fixed, with a built-in hub (webcam on a fixed port, a dock on a laptop socket); Windows
    // says nothing about root port 2, which has a hub.
    private static IReadOnlyList<UsbNode> Laptop()
    {
        var builtIn = Hub("INTERNAL", Device("WEBCAM"), Hub("DOCK", Device("KEYBOARD")));
        builtIn = builtIn with { Children = [builtIn.Children[0] with { UserConnectable = false }, builtIn.Children[1] with { UserConnectable = true }] };
        var root = Hub("ROOT", builtIn, Hub("UNSURE", Device("MOUSE")));
        root = root with { Children = [root.Children[0] with { UserConnectable = false }, root.Children[1]] };
        return [new UsbNode("C1", UsbNodeKind.Controller, "Controller", [root])];
    }

    // Owner decision in #142: only the controller rows collapse; the host and everything below a controller, built-in
    // hubs too, are always open. #370: the rows by port collapse as the controller rows did.
    [Fact]
    public void OnlyTheRowsByPortCanCollapse()
    {
        var viewModel = NewViewModel();

        viewModel.Load(Laptop());

        var groups = Item(viewModel, NodeViewModel.HostId).Children;
        Assert.Equal(["port|INTERNAL|port2", "port|ROOT|port2", PortTree.BuiltInId], groups.Select(item => item.Id));
        Assert.All(groups, group => Assert.True(group.CanExpand));
        Assert.All(All(viewModel.Roots).Where(item => !groups.Contains(item)), item =>
        {
            Assert.False(item.CanExpand);
            Assert.True(item.IsExpanded);
            Assert.False(item.IsCollapsed);
        });
        Assert.DoesNotContain(All(viewModel.Roots), item => item.Id == "INTERNAL"); // The built-in hub is inside the computer: no row.
    }

    [Fact]
    public void TheHostAndEverythingBelowAControllerCannotCollapse()
    {
        var viewModel = NewViewModel();
        viewModel.Load(Laptop());

        foreach (var id in new[] { NodeViewModel.HostId, "ROOT|port2", "UNSURE", "DOCK" })
        {
            var item = Item(viewModel, id);

            item.IsExpanded = false; // As the tree view does for a double-click or an arrow key.

            Assert.True(item.IsExpanded);
            Assert.False(item.IsCollapsed);
            Assert.True(item.ShowsChildren);
        }
    }

    // A collapsed controller hides its tree and its name is bold (#100); expanding it shows the tree as before.
    [Fact]
    public void CollapsingAControllerHidesItsTreeAndExpandingShowsItAgain()
    {
        var viewModel = NewViewModel();
        viewModel.Load(Laptop());
        var controller = Group(viewModel, "C1")!;

        controller.IsExpanded = false;

        Assert.False(controller.ShowsChildren);
        Assert.True(controller.IsCollapsed);

        controller.IsExpanded = true;

        Assert.True(controller.ShowsChildren);
        Assert.False(controller.IsCollapsed);
        Assert.All(All(viewModel.Roots), item => Assert.True(item.IsExpanded));
    }

    private static readonly DisplayMonitor Panel = new("PANEL", null, MonitorOutput.Internal);
    private static readonly DisplayMonitor Dell = new("DELL", "DELL U2723QE", MonitorOutput.Hdmi);
    private static readonly DisplayMonitor Lg = new("LG", "LG HDR 4K", MonitorOutput.DisplayPort);
    private static readonly DisplayMonitor OnDisplayLink = new("DL-MONITOR", "HP E24", MonitorOutput.Indirect);

    private static NodeViewModel? DisplaysGroup(MainViewModel viewModel) =>
        Item(viewModel, NodeViewModel.HostId).Children.SingleOrDefault(item => item.Id == NodeViewModel.DisplaysId);

    // Owner decision in #133: a "Displays" group under the host lists each monitor with its name and output type.
    [Fact]
    public void TheDisplaysGroupListsEachMonitorWithItsTypeUnderTheHost()
    {
        var viewModel = new MainViewModel(null, [], new ComputerIdentity(null, null), () => [Panel, Dell, Lg]);

        viewModel.Load(Desk);

        var host = Item(viewModel, NodeViewModel.HostId);
        Assert.Equal(["port|ROOT|port1", "port|ROOT|port2", NodeViewModel.DisplaysId], host.Children.Select(item => item.Id));
        var group = DisplaysGroup(viewModel)!;
        Assert.Equal(Strings.DisplaysGroup, group.Text);
        Assert.Equal(["Monitor (built-in)", "DELL U2723QE (HDMI)", "LG HDR 4K (DisplayPort)"], group.Children.Select(item => item.Text));
        Assert.True(group.IsLast);
        Assert.False(Group(viewModel, "C1")!.IsLast);
        Assert.True(group.Children[^1].IsLast);
        Assert.All(group.Children.Prepend(group), item =>
        {
            Assert.False(item.CanMark);
            Assert.False(item.CanExpand);
            Assert.Null(item.Status);
            Assert.False(item.IsDisplay); // The DisplayLink note is for DisplayLink devices only.
        });
    }

    // DisplayLink monitors stay under their USB device (#92) and are not listed twice.
    [Fact]
    public void ADisplayLinkMonitorIsNotListedTwice()
    {
        var adapter = Device("DL") with { VendorId = UsbNode.DisplayLinkVendorId };
        var tree = new UsbNode("C1", UsbNodeKind.Controller, "Controller", [Hub("ROOT", Hub("DOCK", adapter))]);
        var viewModel = new MainViewModel(null, [], new ComputerIdentity(null, null), () => [Dell, OnDisplayLink]);

        viewModel.Load([tree]);

        Assert.Equal(["DELL U2723QE (HDMI)"], DisplaysGroup(viewModel)!.Children.Select(item => item.Text));
        Assert.Equal(Strings.DisplayLinkDevice, Item(viewModel, "DL").DisplayNote);
    }

    [Fact]
    public void AnIndirectMonitorIsListedWhenNoDisplayLinkDeviceIsConnected()
    {
        var viewModel = new MainViewModel(null, [], new ComputerIdentity(null, null), () => [OnDisplayLink]);

        viewModel.Load(Desk);

        Assert.Equal([string.Format(CultureInfo.CurrentCulture, Strings.MonitorItem, "HP E24", Strings.OutputIndirect)],
            DisplaysGroup(viewModel)!.Children.Select(item => item.Text));
    }

    [Fact]
    public void PluggingAndUnpluggingAMonitorUpdatesTheGroupAndTheLog()
    {
        var log = new EventLog();
        IReadOnlyList<DisplayMonitor>? monitors = [Panel, Dell];
        var viewModel = new MainViewModel(null, [], new ComputerIdentity(null, null), () => monitors, log);
        viewModel.Load(Desk);
        var panel = DisplaysGroup(viewModel)!.Children[0];

        monitors = [Panel, Dell, Lg];
        viewModel.DisplaysChanged();

        Assert.Equal(["Monitor (built-in)", "DELL U2723QE (HDMI)", "LG HDR 4K (DisplayPort)"],
            DisplaysGroup(viewModel)!.Children.Select(item => item.Text));
        Assert.Same(panel, DisplaysGroup(viewModel)!.Children[0]); // Kept, so a selection survives.

        monitors = [Panel];
        viewModel.DisplaysChanged();

        Assert.Equal(["Monitor (built-in)"], DisplaysGroup(viewModel)!.Children.Select(item => item.Text));
        Assert.True(DisplaysGroup(viewModel)!.Children.Single().IsLast);
        Assert.Contains("Display connected: LG HDR 4K (DisplayPort)", log.Entries.Select(entry => entry.Text));
        Assert.Contains("Display disconnected: DELL U2723QE (HDMI)", log.Entries.Select(entry => entry.Text));
        Assert.Contains("Display disconnected: LG HDR 4K (DisplayPort)", log.Entries.Select(entry => entry.Text));

        monitors = [];
        viewModel.DisplaysChanged();

        Assert.Null(DisplaysGroup(viewModel));
        Assert.True(Item(viewModel, "port|ROOT|port2").IsLast);
    }

    [Fact]
    public void ADisplayChangeUpdatesTheDisplayCount()
    {
        var database = DatabaseFolder.Load("Dell Inc.", "Latitude 7450", status: "verified");
        IReadOnlyList<DisplayMonitor> monitors = [Panel, Dell];
        var viewModel = new MainViewModel(database, [], new ComputerIdentity("Dell Inc.", "Latitude 7450"), () => monitors);
        viewModel.Load(Desk);
        viewModel.Computers.Single().IsChecked = true;

        monitors = [Panel, Dell, Lg, Lg with { Id = "LG2" }];
        viewModel.DisplaysChanged();

        Assert.Contains("External displays: 3, limit 2 (exceeded)", viewModel.StatusRows.Single().Details);
    }

    // A monitor belongs to no controller: selecting it, or the group, keeps what the status covers.
    [Fact]
    public void SelectingAMonitorKeepsTheStatusScope()
    {
        var other = new UsbNode("C2", UsbNodeKind.Controller, "Second controller", [Hub("ROOT2", Device("A"))]);
        var viewModel = new MainViewModel(null, [], new ComputerIdentity(null, null), () => [Panel, Dell]);
        viewModel.IncludeThisComputer = true;
        viewModel.Load([.. Desk, other]);

        viewModel.SelectedNode = Group(viewModel, "C2")!;
        viewModel.SelectedNode = DisplaysGroup(viewModel)!.Children[1];

        Assert.Equal("C2", viewModel.SelectedControllerId);

        viewModel.SelectedNode = Item(viewModel, NodeViewModel.HostId);
        viewModel.SelectedNode = DisplaysGroup(viewModel);

        Assert.Null(viewModel.SelectedControllerId);
        Assert.Equal(string.Format(CultureInfo.CurrentCulture, Strings.StatusFor, viewModel.HostName), viewModel.StatusScope);
    }

    // #820: a monitor in the same Windows container as a USB node is still on the Displays line, never under the node.
    [Fact]
    public void ALinkedMonitorIsShownInTheDisplaysGroupNotUnderItsUsbNode()
    {
        var container = new Guid("6f1d2a6e-0000-4000-8000-000000000001");
        var monitorHub = Hub("MONITOR-HUB", Device("CAM")) with { ContainerId = container };
        var tree = new UsbNode("C1", UsbNodeKind.Controller, "Controller", [Hub("ROOT", monitorHub, Device("MOUSE"))]);
        var samsung = new DisplayMonitor("SAMSUNG", "LS27A600U", MonitorOutput.DisplayPort) { ContainerId = container };
        var log = new EventLog();
        var viewModel = new MainViewModel(null, [], new ComputerIdentity(null, null), () => [Panel, samsung], log);

        viewModel.Load([tree]);

        var hub = Item(viewModel, "MONITOR-HUB");
        Assert.Equal(["MONITOR-HUB|port1"], hub.Children.Select(item => item.Id));
        Assert.Equal(["Monitor (built-in)", "LS27A600U (DisplayPort)"], DisplaysGroup(viewModel)!.Children.Select(item => item.Text));
        Assert.Contains("Display under a USB device: LS27A600U (DisplayPort) under MONITOR-HUB (same Windows container)",
            log.Entries.Select(entry => entry.Text));
    }

    // With nothing in the USB tree the host draws no USB line, only the Displays one (owner 2026-12-25).
    [Fact]
    public void WithNoUsbTreeTheHostHasNoUsbLine()
    {
        var viewModel = new MainViewModel(null, [], new ComputerIdentity(null, null), () => [Panel]);

        viewModel.Load([]);
        Assert.True(Item(viewModel, NodeViewModel.HostId).NoUsbLine);

        viewModel.Load([new UsbNode("C1", UsbNodeKind.Controller, "Controller", [Hub("ROOT", Device("MOUSE"))])]);
        Assert.False(Item(viewModel, NodeViewModel.HostId).NoUsbLine);
    }

    // #828: the host has a second trunk for the Displays line; the USB rows draw it as a guide column, the group's elbow leaves the host itself.
    [Fact]
    public void TheDisplaysLineIsASecondTrunkFromTheHost()
    {
        var tree = new UsbNode("C1", UsbNodeKind.Controller, "Controller", [Hub("ROOT", Device("MOUSE"))]);
        var viewModel = new MainViewModel(null, [], new ComputerIdentity(null, null), () => [Panel]);

        viewModel.Load([tree]);

        var host = Item(viewModel, NodeViewModel.HostId);
        var displays = DisplaysGroup(viewModel)!;
        Assert.NotNull(host.DisplayTrunkColor);
        Assert.Empty(displays.Guides);
        Assert.True(displays.IsLastRow);
        Assert.All(host.Rows.Where(row => row != displays), row => Assert.Equal([host.DisplayTrunkColor], row.Guides));
        Assert.True(host.Rows.Where(row => row != displays).Last().IsLastRow);
    }

    [Fact]
    public void WhenEveryMonitorIsLinkedTheyAreStillInTheDisplaysGroup()
    {
        var container = new Guid("6f1d2a6e-0000-4000-8000-000000000001");
        var tree = new UsbNode("C1", UsbNodeKind.Controller, "Controller", [Hub("ROOT", Hub("MONITOR-HUB", (UsbNode?)null) with { ContainerId = container })]);
        IReadOnlyList<DisplayMonitor> monitors = [new DisplayMonitor("SAMSUNG", "LS27A600U", MonitorOutput.DisplayPort) { ContainerId = container }];
        var viewModel = new MainViewModel(null, [], new ComputerIdentity(null, null), () => monitors);

        viewModel.Load([tree]);

        Assert.Equal(["display|SAMSUNG"], DisplaysGroup(viewModel)!.Children.Select(item => item.Id));
        Assert.Empty(Item(viewModel, "MONITOR-HUB").Children);

        monitors = [];
        viewModel.DisplaysChanged();

        Assert.Null(DisplaysGroup(viewModel));
    }

    // Owner decisions in #144 and #296: with a Mac-like profile (no MST) checked, the second DisplayPort monitor is
    // duplicated: every display stays green, the profile is stable with a No MST warning and a finding.
    [Fact]
    public void WithoutMstTheProfileIsStableWithAWarning()
    {
        var database = DatabaseFolder.Load("Apple", "Mac17,5", status: "verified", name: "MacBook Neo", mst: "false");
        DisplayMonitor first = new("A", "LS27A600U", MonitorOutput.DisplayPort);
        DisplayMonitor second = new("B", "LS27A600U", MonitorOutput.DisplayPort);
        var viewModel = new MainViewModel(database, [], new ComputerIdentity("LENOVO", "21JK"), () => [Panel, first, second]);
        viewModel.Load(Desk);

        viewModel.Computers.Single().IsChecked = true;

        Assert.Equal(ConnectionStatus.Green, Item(viewModel, "display|A").Status);
        Assert.Equal(ConnectionStatus.Green, Item(viewModel, "display|B").Status);
        Assert.Equal("MST", Item(viewModel, "display|B").WarningBadge); // A warning on the duplicated display.
        // Its line is orange and its hover explains it, but its status stays stable (owner 2026-11-18).
        Assert.Equal(StatusColors.Hex(ConnectionStatus.Orange), Item(viewModel, "display|B").LineColor);
        Assert.Equal(StatusColors.Hex(ConnectionStatus.Orange), Item(viewModel, "display|B").ElbowColor);
        Assert.Contains("does not natively support MST", Item(viewModel, "display|B").StatusText, StringComparison.Ordinal);
        Assert.Equal(StatusColors.None, Item(viewModel, "display|B").RowTint);
        Assert.Null(Item(viewModel, "display|A").WarningBadge);
        // The exported text tree says "⚠ MST" too, once (the duplicated display only).
        var text = string.Join(Environment.NewLine, viewModel.Roots.Select(root => TreeText.Render(root)));
        Assert.Single(text.Split(Environment.NewLine), line => line.EndsWith(" ⚠ MST", StringComparison.Ordinal));
        Assert.DoesNotContain("no MST", text, StringComparison.Ordinal);
        // The report's tree carries it as an "MST" badge on that display only (#460).
        var badged = viewModel.Roots.SelectMany(UsbHelper.App.Report.ReportRow.Of).Where(each => each.Badges.Contains("MST"));
        Assert.Equal(Item(viewModel, "display|B").Text, Assert.Single(badged).Text);
        var row = viewModel.StatusRows.Single();
        Assert.Equal("within limits", row.Word);
        Assert.Contains(row.Details, line => line.Contains("no MST", StringComparison.Ordinal));
        Assert.Null(Item(viewModel, "display|PANEL").Status);
        Assert.Contains(viewModel.Findings, finding =>
            finding.Message == "⚠ No MST on MacBook Neo: this display is duplicated. Use a second USB-C port or DisplayLink to extend it.");
    }

    // A tag about a display ("MST") is for displays only: a camera that dropped frames says so in words, in the tree,
    // the text tree and the PDF.
    [Fact]
    public void AUsbDeviceWithATestWarningNeverGetsADisplayTag()
    {
        var viewModel = NewViewModel();
        viewModel.Load(Desk);
        static IEnumerable<NodeViewModel> All(IEnumerable<NodeViewModel> items) => items.SelectMany(item => All(item.Children).Prepend(item));
        var devices = All(viewModel.Roots).Where(item => item.IsDevice).ToList();
        Assert.NotEmpty(devices);

        viewModel.Tests.Av.Warnings.AddRange(devices.Select(device => (device.Text, "4 dropped frames")));
        viewModel.Tests.WarningsChanged!();

        Assert.All(devices, device => Assert.Equal("4 dropped frames", device.WarningBadge));
        var text = string.Join(Environment.NewLine, viewModel.Roots.Select(root => TreeText.Render(root)));
        Assert.Contains(" ⚠ 4 dropped frames", text, StringComparison.Ordinal);
        Assert.DoesNotContain("MST", text, StringComparison.Ordinal);
        var badges = viewModel.Roots.SelectMany(UsbHelper.App.Report.ReportRow.Of).SelectMany(row => row.Badges).ToList();
        Assert.Contains("4 dropped frames", badges);
        Assert.DoesNotContain("MST", badges);

        // Several warnings: the tag stays short, the hover and the text tree say them all.
        viewModel.Tests.Av.Warnings.Add((devices[0].Text, "Computer busy during the test"));
        viewModel.Tests.WarningsChanged!();

        Assert.Equal("4 dropped frames +1", devices[0].WarningBadge);
        Assert.Equal("4 dropped frames, Computer busy during the test", devices[0].StatusText);
        Assert.Contains("⚠ 4 dropped frames, Computer busy during the test", TreeText.Render(viewModel.Roots[0]), StringComparison.Ordinal);
    }

    [Fact]
    public void ThereIsNoDisplaysGroupWhenTheMonitorsAreUnknown()
    {
        var viewModel = NewViewModel();

        viewModel.Load(Desk);

        Assert.Null(DisplaysGroup(viewModel));
    }

    [Fact]
    public void ExportNeedsManufacturerAndModel()
    {
        Assert.False(NewViewModel().CanExport);

        var viewModel = new MainViewModel(null, [], new ComputerIdentity("Dell Inc.", "Latitude 7450", "CPU", "windows-intel"));
        Assert.False(viewModel.CanExport); // The USB tree is still being read.
        viewModel.Load(Desk);

        Assert.True(viewModel.CanExport);
        Assert.Contains("manufacturer: \"Dell Inc.\"", viewModel.ExportProfile());
        Assert.Contains("Detected: USB controllers: 1, external hubs: 1", viewModel.ExportProfile());
    }

    [Fact]
    public void DatabaseErrorsAreListedWithFileAndLine()
    {
        var viewModel = new MainViewModel(null, [new DatabaseError("computers/c.yaml", 4, "Unknown field 'x'.")], new ComputerIdentity(null, null));

        Assert.True(viewModel.HasDatabaseErrors);
        Assert.Equal(["computers/c.yaml:4: Unknown field 'x'."], viewModel.DatabaseErrors);
        Assert.Empty(viewModel.OperatingSystems);
        Assert.Empty(viewModel.Computers);
    }

    // C1 is the desk (hub, keyboard, mouse: 3 connected); C2 has a phone in its root hub (1). Platform "os-p" allows no hub
    // in front of a device (max_tiers 2), so C1 is unstable and C2 stable. "os-p" is the detected platform, so it is checked at start.
    private static readonly UsbNode Phone =
        new("C2", UsbNodeKind.Controller, "Second controller", [Hub("ROOT2", Device("PHONE"))]);

    private static MainViewModel TwoControllers(params UsbNode[] controllers)
    {
        var database = DatabaseFolder.Load("Dell Inc.", "Latitude 7450", status: "verified", platformLimits: "max_tiers: 2");
        var viewModel = new MainViewModel(database, [], new ComputerIdentity("Dell Inc.", "Latitude 7450", Platform: "os-p"));
        viewModel.Load(controllers.Length == 0 ? [.. Desk, Phone] : controllers);
        return viewModel;
    }

    private static string Word(MainViewModel viewModel) => Assert.Single(viewModel.StatusRows).Word;

    [Fact]
    public void AtStartTheControllerWithMostDevicesIsSelectedAndTheStatusFollowsIt()
    {
        var viewModel = TwoControllers(Phone, Desk[0]);

        Assert.Equal("C1", viewModel.SelectedControllerId);
        Assert.Equal("exceeds limit", Word(viewModel));
        Assert.Contains(viewModel.Findings, finding => finding.Header == "Predicted · KEYBOARD");
        Assert.Equal(StatusColors.Hex(ConnectionStatus.Purple), viewModel.OverallColor);
    }

    [Fact]
    public void ClickingAnotherControllerOrADeviceUnderItSwitches()
    {
        var viewModel = TwoControllers();

        viewModel.SelectedNode = Group(viewModel, "C2")!;

        // #399: the selection steers the tree; the status covers the whole computer, KEYBOARD on C1 included.
        Assert.Equal("C2", viewModel.SelectedControllerId);
        Assert.Equal("exceeds limit", Word(viewModel));
        Assert.Equal(StatusColors.Hex(ConnectionStatus.Purple), viewModel.OverallColor);
        Assert.Contains(viewModel.Findings, finding => finding.Header.EndsWith("KEYBOARD", StringComparison.Ordinal));
        Assert.Equal(StatusColors.Hex(ConnectionStatus.Purple), Item(viewModel, "KEYBOARD").LineColor); // The tree is unchanged.

        viewModel.SelectedNode = Item(viewModel, "KEYBOARD");

        Assert.Equal("C1", viewModel.SelectedControllerId);
        Assert.Equal("exceeds limit", Word(viewModel));

        viewModel.SelectedNode = Item(viewModel, "PHONE");

        Assert.Equal("C2", viewModel.SelectedControllerId);
    }

    [Fact]
    public void ClickingTheHostCoversAllControllers()
    {
        var viewModel = TwoControllers();
        viewModel.SelectedNode = Group(viewModel, "C2")!;

        viewModel.SelectedNode = Item(viewModel, NodeViewModel.HostId);

        Assert.Null(viewModel.SelectedControllerId);
        Assert.Equal("exceeds limit", Word(viewModel));
        Assert.Contains(viewModel.Findings, finding => finding.Header == "Predicted · KEYBOARD");
    }

    [Fact]
    public void WhenTheSelectedControllerIsRemovedTheOneWithMostDevicesIsSelected()
    {
        var other = new UsbNode("C3", UsbNodeKind.Controller, "Third controller", [Hub("ROOT3", Device("A"), Device("B"))]);
        var viewModel = TwoControllers([.. Desk, Phone, other]);
        viewModel.SelectedNode = Group(viewModel, "C1")!;

        viewModel.Apply([new UsbChange(UsbChangeKind.Removed, null, Desk[0])]);

        Assert.Equal("C3", viewModel.SelectedControllerId);
        Assert.Equal("missing", Word(viewModel)); // #399: the whole computer, so the keyboard that went with C1 shows.
    }

    [Fact]
    public void OnATieTheFirstControllerInTheTreeIsSelected()
    {
        var other = new UsbNode("C3", UsbNodeKind.Controller, "Third controller", [Hub("ROOT3", Device("A"))]);

        Assert.Equal("C3", TwoControllers(other, Phone).SelectedControllerId);
    }

    [Fact]
    public void BuiltInHubsDoNotCountAsDevicesWhenSelecting()
    {
        // C4: a built-in hub (on a port that is not user-connectable) with a camera: 1 device. C5: a dock with a device: 2.
        var root = Hub("ROOT4", Hub("BUILTIN", Device("CAMERA")));
        root = root with { Children = [root.Children[0] with { UserConnectable = false }] };
        var builtIn = new UsbNode("C4", UsbNodeKind.Controller, "Built-in controller", [root]);
        var external = new UsbNode("C5", UsbNodeKind.Controller, "Fifth controller", [Hub("ROOT5", Hub("DOCK", Device("D")))]);

        Assert.Equal("C5", TwoControllers(builtIn, external).SelectedControllerId);
    }

    // #399: "Disconnected and reconnected devices" and "Findings" show only when something is listed under them, and the
    // window is told when that changes.
    [Fact]
    public void AHeadingWithNothingUnderItIsHidden()
    {
        var viewModel = NewViewModel();
        viewModel.Load([new UsbNode("C1", UsbNodeKind.Controller, "Controller", [Hub("ROOT", Device("MOUSE"))])]);
        var raised = new List<string?>();
        viewModel.PropertyChanged += (_, e) => raised.Add(e.PropertyName);
        Assert.False(viewModel.HasDisconnected);
        Assert.False(viewModel.HasFindings);

        // A device with a problem is a finding; when it is gone, it is listed as disconnected.
        viewModel.Load([new UsbNode("C1", UsbNodeKind.Controller, "Controller", [Hub("ROOT", Device("MOUSE") with { Problem = "Device descriptor request failed" })])]);
        Assert.True(viewModel.HasFindings);
        viewModel.Load([new UsbNode("C1", UsbNodeKind.Controller, "Controller", [Hub("ROOT", (UsbNode?)null)])]);

        Assert.True(viewModel.HasDisconnected);
        Assert.Contains(nameof(MainViewModel.HasFindings), raised);
        Assert.Contains(nameof(MainViewModel.HasDisconnected), raised);
    }

    [Fact]
    public void TheStatusFieldNamesWhatItCovers()
    {
        var viewModel = TwoControllers();
        viewModel.IncludeThisComputer = true;

        // #399: the computer by its name, never a controller's own name, whatever is selected.
        Assert.Equal($"For: {viewModel.ShortHostName}", viewModel.StatusScope);

        viewModel.SelectedNode = Item(viewModel, NodeViewModel.HostId);

        Assert.Equal($"For: {viewModel.ShortHostName}", viewModel.StatusScope);
    }

    // Not measured: only the ticked systems are judged, so the status never says it is for this computer.
    [Fact]
    public void TheStatusFieldNamesNoComputerWhenItIsNotMeasured()
    {
        var viewModel = TwoControllers();
        Assert.Null(viewModel.StatusScope);
        var raised = new List<string?>();
        viewModel.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        viewModel.IncludeThisComputer = true;
        Assert.NotNull(viewModel.StatusScope);
        viewModel.IncludeThisComputer = false;

        Assert.Null(viewModel.StatusScope);
        Assert.Contains(nameof(MainViewModel.StatusScope), raised);
    }

    // #298: one USB 3 hub is a hub on USB 2 and a hub on USB 3.
    [Fact]
    public void AUsbThreeHubCountsOnceOnEachBus()
    {
        var viewModel = NewViewModel();
        var root = RootWithBuses("ROOT", Hub("HUB-USB2", Device("KEYBOARD")), Hub("HUB-USB3", Device("DISK")));

        viewModel.Load([new UsbNode("C1", UsbNodeKind.Controller, "Controller", [root])]);

        Assert.Equal("Hubs: 2 (1+1), devices: 2, deepest tier: 3", Item(viewModel, NodeViewModel.HostId).Counts);
        Assert.Equal("Hubs: 2 (1+1)", viewModel.BusCountsHubs);
    }

    [Fact]
    public void ACableMarkOfThreeHubsOnAUsbThreePortAddsThreeHubsOnUsbThree()
    {
        var viewModel = NewViewModel();
        var root = RootWithBuses("ROOT", Hub("HUB-USB2", Device("KEYBOARD")), Hub("HUB-USB3", Device("DISK")));
        viewModel.Load([new UsbNode("C1", UsbNodeKind.Controller, "Controller", [root])]);

        Item(viewModel, "HUB-USB3").Mark = CableMark.OfHubs(3);

        Assert.Equal("Hubs: 5 (1+4), devices: 2, deepest tier: 6", Item(viewModel, NodeViewModel.HostId).Counts);
    }

    [Fact]
    public void WithoutAnyKnownBusOnlyTheHubTotalIsShown()
    {
        var viewModel = NewViewModel();

        viewModel.Load([new UsbNode("C1", UsbNodeKind.Controller, "Controller", [Hub("ROOT", Hub("DOCK", Device("KEYBOARD")))])]);

        Assert.Equal("Hubs: 1", viewModel.BusCountsHubs);
        Assert.Equal("Hubs: 1, devices: 1, deepest tier: 3", Item(viewModel, NodeViewModel.HostId).CountsTip);
    }

    // #298: judged per bus; the status line shows the hubs as everywhere and names the bus over its limit.
    [Fact]
    public void AnExceededHubLimitShowsTheHubsPerBusAndTheBusOverIt()
    {
        var database = DatabaseFolder.Load("Dell Inc.", "Latitude 7450", status: "verified", platformLimits: "max_hubs: 1");
        var viewModel = new MainViewModel(database, [], new ComputerIdentity("Dell Inc.", "Latitude 7450", Platform: "os-p"));
        var root = RootWithBuses("ROOT", Hub("HUB-USB2", Hub("INNER", Device("KEYBOARD"))), Hub("HUB-USB3", Device("DISK")));

        viewModel.Load([new UsbNode("C1", UsbNodeKind.Controller, "Controller", [root])]);

        Assert.Contains("External hubs: 3 (2+1), limit 1 on USB 2 (exceeded)", viewModel.StatusRows[0].Details);
    }

    [Fact]
    public void TheSelectedControllersStatusUsesTheWholeComputersHubCount()
    {
        // One hub on each controller; platform "os-p" allows one hub, so each hub is above the computer's maximum.
        var database = DatabaseFolder.Load("Dell Inc.", "Latitude 7450", status: "verified", platformLimits: "max_hubs: 1");
        var viewModel = new MainViewModel(database, [], new ComputerIdentity("Dell Inc.", "Latitude 7450", Platform: "os-p"));
        var dock = new UsbNode("C6", UsbNodeKind.Controller, "Dock controller", [Hub("ROOT6", Hub("DOCK", Device("D")))]);
        viewModel.Load([.. Desk, dock]);

        Assert.Equal("C1", viewModel.SelectedControllerId);
        Assert.Equal("exceeds limit", Word(viewModel));
        Assert.Contains("External hubs: 2, limit 1 (exceeded)", viewModel.StatusRows[0].Details);
        Assert.Equal(StatusColors.Hex(ConnectionStatus.Purple), Item(viewModel, "HUB").LineColor);
    }

    // Owner decision in #142: at start only the busiest controller, the selected one (#73), is open.
    [Fact]
    public void AtStartOnlyTheBusiestControllerIsOpen()
    {
        var other = new UsbNode("C3", UsbNodeKind.Controller, "Third controller", [Hub("ROOT3", Device("A"))]);

        var viewModel = TwoControllers(Phone, Desk[0], other);

        Assert.Equal("C1", viewModel.SelectedControllerId);
        Assert.True(Group(viewModel, "C1")!.IsExpanded);
        Assert.True(Group(viewModel, "C2")!.IsCollapsed);
        Assert.True(Group(viewModel, "C3")!.IsCollapsed);
        Assert.True(Item(viewModel, NodeViewModel.HostId).IsExpanded);
        Assert.True(Item(viewModel, "ROOT2|port1").IsExpanded); // Only the port's row is collapsed.
    }

    [Fact]
    public void AControllerWithNoDevicesStartsCollapsed()
    {
        var empty = new UsbNode("C1", UsbNodeKind.Controller, "Controller", [Hub("ROOT", null, null)]);
        var viewModel = NewViewModel();

        viewModel.Load([empty]);

        Assert.Empty(Item(viewModel, NodeViewModel.HostId).Children); // #370: nothing on its ports, so no row at all.
    }

    [Fact]
    public void LiveUpdatesKeepTheUsersControllerChoice()
    {
        var viewModel = TwoControllers(Phone, Desk[0]);
        Group(viewModel, "C1")!.IsExpanded = false;
        Group(viewModel, "C2")!.IsExpanded = true;

        viewModel.Apply([new UsbChange(UsbChangeKind.Added, "ROOT2", Port("ROOT2", 2, Device("STICK")))]);
        viewModel.Apply([new UsbChange(UsbChangeKind.Removed, "ROOT", Port("ROOT", 2, null))]);

        Assert.True(Group(viewModel, "C1")!.IsCollapsed);
        Assert.True(Group(viewModel, "C2")!.IsExpanded);
    }

    // Owner decision in #208: until the user acts, a controller that grows past the selected one is selected and opened.
    private static readonly UsbNode EmptyFirst = new("C1", UsbNodeKind.Controller, "Controller", [Hub("ROOT", null, null)]);

    private static readonly UsbNode EmptySecond = new("C2", UsbNodeKind.Controller, "Second controller", [Hub("ROOT2", null, null)]);

    private static UsbChange Plug(string hubId, int port, UsbNode node) => new(UsbChangeKind.Added, hubId, Port(hubId, port, node));

    [Fact]
    public void ADockPluggedInAfterStartIsSelectedAndOpened()
    {
        var viewModel = TwoControllers(EmptyFirst, EmptySecond);
        Assert.Empty(Item(viewModel, NodeViewModel.HostId).Children); // #370: empty ports have no rows.

        viewModel.Apply([Plug("ROOT2", 1, Hub("DOCK", Device("D1"), Device("D2")))]);

        Assert.Equal("C2", viewModel.SelectedControllerId);
        Assert.True(Group(viewModel, "C2")!.IsExpanded);
        Assert.Null(Group(viewModel, "C1"));
    }

    [Fact]
    public void TheSelectedControllerStaysSelectedWhenItShrinks()
    {
        var viewModel = TwoControllers(Phone, Desk[0]);
        Assert.Equal("C1", viewModel.SelectedControllerId);

        // The hub with the keyboard, then the mouse drop out: C1 has fewer devices than C2, but nothing grew.
        viewModel.Apply([new UsbChange(UsbChangeKind.Removed, "ROOT", Port("ROOT", 1, null))]);
        viewModel.Apply([new UsbChange(UsbChangeKind.Removed, "ROOT", Port("ROOT", 2, null))]);

        Assert.Equal("C1", viewModel.SelectedControllerId);
        Assert.True(Group(viewModel, "C1")!.IsExpanded); // It still shows the disconnected devices.
    }

    // #212: disconnected devices count, so a dropped dock keeps its place against a small new device elsewhere.
    [Fact]
    public void ADroppedTreeKeepsItsPlaceUntilABiggerTreeArrives()
    {
        var viewModel = TwoControllers(EmptySecond, Desk[0]);
        Assert.Equal("C1", viewModel.SelectedControllerId);
        viewModel.Apply([new UsbChange(UsbChangeKind.Removed, "ROOT", Port("ROOT", 1, null))]);
        viewModel.Apply([new UsbChange(UsbChangeKind.Removed, "ROOT", Port("ROOT", 2, null))]);

        viewModel.Apply([Plug("ROOT2", 1, Device("STICK"))]);

        Assert.Equal("C1", viewModel.SelectedControllerId);
        Assert.True(Group(viewModel, "C1")!.IsExpanded);
        Assert.True(Group(viewModel, "C2")!.IsCollapsed);

        viewModel.Apply([Plug("ROOT2", 2, Hub("DOCK", Device("D1"), Device("D2"), Device("D3")))]);

        Assert.Equal("C2", viewModel.SelectedControllerId);
    }

    // #68 stays: the busiest pick at start and on Refresh counts connected hubs and devices only (#212 review).
    [Fact]
    public void RefreshPicksTheControllerWithConnectedDevicesOverADroppedTree()
    {
        var viewModel = TwoControllers(Phone, Desk[0]);
        viewModel.RefreshRequested += () => { };
        viewModel.Apply([new UsbChange(UsbChangeKind.Removed, "ROOT", Port("ROOT", 1, null))]);
        viewModel.Apply([new UsbChange(UsbChangeKind.Removed, "ROOT", Port("ROOT", 2, null))]);

        viewModel.RequestRefresh(clearLog: false);
        viewModel.Load([Phone, new UsbNode("C1", UsbNodeKind.Controller, "Controller", [Hub("ROOT", null, null)])], monitors: []);

        Assert.Equal("C2", viewModel.SelectedControllerId);
    }

    [Fact]
    public void AControllerThatGrowsSwitchesOnlyWhenItHasMoreThanTheSelectedOne()
    {
        // C1: hub, keyboard and mouse (3). C2: phone (1) and three free ports.
        var phone = new UsbNode("C2", UsbNodeKind.Controller, "Second controller", [Hub("ROOT2", Device("PHONE"), null, null, null)]);
        var viewModel = TwoControllers(phone, Desk[0]);

        viewModel.Apply([Plug("ROOT2", 2, Device("STICK"))]);
        viewModel.Apply([Plug("ROOT2", 3, Device("CARD"))]);

        Assert.Equal("C1", viewModel.SelectedControllerId); // 3 against 3: a tie does not switch.

        viewModel.Apply([Plug("ROOT2", 4, Device("DISK"))]);

        Assert.Equal("C2", viewModel.SelectedControllerId);
        Assert.True(Group(viewModel, "C2")!.IsExpanded);
        Assert.True(Group(viewModel, "C1")!.IsCollapsed);
    }

    [Fact]
    public void AfterTheUserSelectsAnItemTheControllerIsNotSwitched()
    {
        // #370: an empty controller has no row; the user selects a device on the first controller.
        var viewModel = TwoControllers(Desk[0], EmptySecond);
        viewModel.SelectedNode = Item(viewModel, "MOUSE");

        viewModel.Apply([Plug("ROOT2", 1, Hub("DOCK", Device("D1"), Device("D2"), Device("D3"), Device("D4")))]);

        Assert.Equal("C1", viewModel.SelectedControllerId);
    }

    [Fact]
    public void AfterTheUserSelectsAMonitorTheControllerIsNotSwitched()
    {
        var viewModel = new MainViewModel(null, [], new ComputerIdentity(null, null), () => [Panel, Dell]);
        viewModel.Load([EmptyFirst, EmptySecond]);
        viewModel.SelectedNode = DisplaysGroup(viewModel)!.Children[1];

        viewModel.Apply([Plug("ROOT2", 1, Hub("DOCK", Device("D1")))]);

        Assert.Equal("C1", viewModel.SelectedControllerId);
    }

    [Fact]
    public void AfterTheUserOpensOrClosesAControllerNothingIsSwitchedOrOpened()
    {
        var viewModel = TwoControllers(Phone, Desk[0]);
        Group(viewModel, "C2")!.IsExpanded = true;

        viewModel.Apply([Plug("ROOT2", 1, Hub("DOCK", Device("D1"), Device("D2"), Device("D3")))]);

        Assert.Equal("C1", viewModel.SelectedControllerId);
        Assert.True(Group(viewModel, "C1")!.IsExpanded);
        Assert.True(Group(viewModel, "C2")!.IsExpanded);
    }

    [Fact]
    public void RefreshFollowsAgainFromTheBusiestController()
    {
        var viewModel = TwoControllers(Phone, Desk[0]);
        viewModel.RefreshRequested += () => { };
        viewModel.SelectedNode = Group(viewModel, "C2")!;

        viewModel.RequestRefresh(clearLog: false);
        viewModel.Load([Phone, Desk[0]], monitors: []);

        Assert.Equal("C1", viewModel.SelectedControllerId);
        Assert.Null(viewModel.SelectedNode);
        Assert.True(Group(viewModel, "C1")!.IsExpanded);
        Assert.True(Group(viewModel, "C2")!.IsCollapsed);

        viewModel.Apply([Plug("ROOT2", 1, Hub("DOCK", Device("D1"), Device("D2"), Device("D3")))]);

        Assert.Equal("C2", viewModel.SelectedControllerId);
    }

    // The Displays group (#133) stays open and has no control.
    [Fact]
    public void TheDisplaysGroupCannotCollapse()
    {
        var viewModel = new MainViewModel(null, [], new ComputerIdentity(null, null), () => [Panel]);
        viewModel.Load(Desk);
        var group = Item(viewModel, NodeViewModel.DisplaysId);

        group.IsExpanded = false;

        Assert.False(group.CanExpand);
        Assert.True(group.IsExpanded);
    }

    // Owner decision in #100: the window never says a limit is unverified or not verified; the log keeps it.
    [Fact]
    public void TheWindowNeverSaysUnverifiedButTheLogDoes()
    {
        var log = new EventLog();
        var database = DatabaseFolder.Load("Dell Inc.", "Latitude 7450", status: "unverified");
        var viewModel = new MainViewModel(database, [], new ComputerIdentity("Dell Inc.", "Latitude 7450"), () => External(3), log);
        viewModel.Load(Desk);

        viewModel.Computers.Single().IsChecked = true;

        var finding = Assert.Single(viewModel.Findings);
        Assert.Equal("3 external displays are active; displays.max_external is 2.", finding.Message);
        Assert.Contains("External displays: 3, limit 2 (exceeded)", viewModel.StatusRows.Single().Details);
        var shown = viewModel.Findings.SelectMany(item => new[] { item.Header, item.Message })
            .Concat(viewModel.StatusRows.SelectMany(row => row.Details.Prepend(row.Word).Prepend(row.Label)))
            .Concat(All(viewModel.Roots).Select(item => item.Text));
        Assert.DoesNotContain(shown, text => text.Contains("verified", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(log.Entries, entry => entry.Text.EndsWith("displays.max_external is 2 (unverified limit).", StringComparison.Ordinal));
        Assert.Contains(log.Entries, entry => entry.Text.Contains("comes from an unverified profile", StringComparison.Ordinal));
    }

    // #232: the PDF needs the tree and the unlock; the export popup asks for the room name.
    private static (MainViewModel ViewModel, CodeEntitlements Entitlements) PdfViewModel()
    {
        var log = new EventLog();
        var settings = new SettingsViewModel();
        var entitlements = new CodeEntitlements(TestKeys, settings, log);
        return (new MainViewModel(null, [], new ComputerIdentity(null, null), log: log, settings: settings, entitlements: entitlements), entitlements);
    }

    [Fact]
    public void ThePdfIsUnavailableWhileLocked()
    {
        var (viewModel, _) = PdfViewModel();
        viewModel.Load(Desk, monitors: []);

        Assert.Equal("Enter a code to unlock PDF reports", viewModel.PdfTip);
        var options = new ExportOptions(viewModel);
        Assert.False(options.PdfAvailable);
        Assert.Equal("Unlock for PDF report", options.PdfLabel);
        Assert.Equal(ExportParts.None, options.Parts); // Nothing ticked: Save waits for a tick.
        options.IncludePdf = true;
        Assert.False(options.IncludePdf);
        Assert.False(options.CanSave);
        Assert.Equal("Tick at least one part to export", options.Hint);
    }

    // Open is enabled only with exactly one part ticked: that one file opens in its app from a temporary folder.
    [Fact]
    public void OpenNeedsExactlyOnePart()
    {
        var (viewModel, _) = PdfViewModel();
        viewModel.Load(Desk, monitors: []);
        var options = new ExportOptions(viewModel);

        Assert.False(options.CanOpen); // Nothing ticked.
        options.IncludeLog = true;
        Assert.True(options.CanOpen);
        options.IncludeTree = true;
        Assert.False(options.CanOpen); // Two parts make a zip: Save only.
        Assert.True(options.CanSave);
        options.IncludeLog = false;
        Assert.True(options.CanOpen);
    }

    [Fact]
    public void ThePdfIsAvailableWhenUnlockedWithTheTree()
    {
        var (viewModel, entitlements) = PdfViewModel();
        Assert.Equal(UnlockResult.Unlocked, entitlements.Unlock(TestEmail, TestCode));
        Assert.Equal("Wait until the USB tree is read", viewModel.PdfTip);

        viewModel.Load(Desk, monitors: []);

        Assert.Null(viewModel.PdfTip);
        var options = new ExportOptions(viewModel);
        Assert.Equal("PDF report", options.PdfLabel);
        entitlements.Remove();
        Assert.NotNull(viewModel.PdfTip);
        Assert.Equal("Unlock for PDF report", options.PdfLabel);
    }

    // The export popup: only the PDF is ticked at first; the PDF needs a room name (#232).
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ThePopupTicksOnlyThePdfAndTheNameIsOptional(string room)
    {
        var (viewModel, entitlements) = PdfViewModel();
        Assert.Equal(UnlockResult.Unlocked, entitlements.Unlock(TestEmail, TestCode));
        viewModel.Load(Desk, monitors: []);
        viewModel.RoomName = room;
        var options = new ExportOptions(viewModel);

        Assert.Equal(ExportParts.Pdf, options.Parts);
        Assert.Null(options.Hint);
        Assert.True(options.CanSave);

        options.Name = "Room 4.12";
        Assert.True(options.CanSave);
        Assert.Equal("Room 4.12", viewModel.RoomName);
        Assert.EndsWith(".pdf", options.FileName);

        options.IncludeLog = true;
        Assert.Equal(ExportParts.Pdf | ExportParts.Log, options.Parts);
        Assert.EndsWith(".zip", options.FileName);

        options.IncludePdf = false;
        Assert.Equal(ExportParts.Log, options.Parts);
        Assert.EndsWith(".txt", options.FileName);

        options.TickAll();
        Assert.Equal(ExportParts.All, options.Parts);
    }

    [Fact]
    public void ThePdfFileNameHasTheRoomAndTheTime()
    {
        var viewModel = NewViewModel();
        viewModel.RoomName = " Room 4/12 ";

        Assert.Equal("Room 4-12_2026-11-13_09.05.pdf", viewModel.SaveFileName(ExportParts.Pdf, new DateTime(2026, 11, 13, 9, 5, 7)));
    }

    [Fact]
    public void ThePdfUsesTheVectorLogoBeforeThePng()
    {
        var pngs = new Dictionary<int, string> { [256] = "logo-256.png", [512] = "logo-512.png" };

        Assert.Equal("logo.svg", MainViewModel.ReportLogo(new Branding("Acme AB", "logo-original.svg", pngs, "logo.svg", Luminance: 0)));
        Assert.Equal("logo-512.png", MainViewModel.ReportLogo(new Branding("Acme AB", "logo-original.png", pngs, null, Luminance: 0)));
        Assert.Null(MainViewModel.ReportLogo(new Branding("Acme AB", null, new Dictionary<int, string>(), null)));
        Assert.Null(MainViewModel.ReportLogo(null));
    }

    // The report and the export name the database and the philosophy in use (#389).
    [Fact]
    public void TheReportAndTheExportNameTheDatabaseAndThePhilosophy()
    {
        var viewModel = new MainViewModel(DatabaseFolder.Load("Dell Inc.", "Latitude 7450", status: "verified"), [], new ComputerIdentity("Dell Inc.", "Latitude 7450"));
        viewModel.Load(Desk);

        var report = viewModel.Report(new DateTime(2026, 11, 24, 12, 0, 0), null, null, "0.11.0");

        Assert.Equal("Database v6", report.Database);
        Assert.Equal(viewModel.Guide?.Name, report.Philosophy);
    }

    // A v4 philosophy is named by its file and signer (#389, #396, owner 2026-12-10); the report takes it from the setup export.
    [Fact]
    public void AV4PhilosophyIsNamedWithItsFileAndSignOff()
    {
        var viewModel = new MainViewModel(DatabaseFormats.Read(4, EmbeddedDatabase.Files()[4]), [], new ComputerIdentity("Dell Inc.", "Latitude 7450", Platform: "windows-intel"));
        viewModel.Load(Desk);

        var report = viewModel.Report(new DateTime(2026, 11, 24, 12, 0, 0), null, null, "0.11.0");

        Assert.Equal(viewModel.Guide!.ReportLine, report.Philosophy);
        Assert.StartsWith($"{viewModel.Guide.File[(viewModel.Guide.File.LastIndexOf('/') + 1)..]} · ", report.Philosophy);
        Assert.DoesNotContain("signed off", report.Philosophy);
    }

    [Fact]
    public void TheReportNamesTheLicensedEmailOnlyWhenUnlocked()
    {
        var (viewModel, entitlements) = PdfViewModel();
        viewModel.Load(Desk, monitors: []);
        var created = new DateTime(2026, 11, 13, 9, 30, 0);

        Assert.Null(viewModel.Report(created, null, null, "0.9.0").LicensedTo);
        Assert.Equal(UnlockResult.Unlocked, entitlements.Unlock(TestEmail, TestCode));
        Assert.Equal(TestEmail, viewModel.Report(created, null, null, "0.9.0").LicensedTo);
    }

    // One part alone is written as that file, not as a zip.
    [Fact]
    public void ThePdfAloneIsWrittenAsAPdf()
    {
        var (viewModel, entitlements) = PdfViewModel();
        Assert.Equal(UnlockResult.Unlocked, entitlements.Unlock(TestEmail, TestCode));
        viewModel.Load(Desk, monitors: []);
        using var output = new MemoryStream();

        viewModel.Export(output, ExportParts.Pdf, [], new DateTime(2026, 11, 13, 9, 30, 0), "0.9.0-test");

        Assert.Equal("%PDF"u8.ToArray(), output.ToArray()[..4]);
    }

    // The PDF alone while it cannot be made: an error, never an empty file saved as a success.
    [Fact]
    public void ThePdfAloneFailsWhenItIsUnavailable()
    {
        var (viewModel, _) = PdfViewModel();
        viewModel.Load(Desk, monitors: []);
        using var output = new MemoryStream();

        Assert.Throws<InvalidOperationException>(() => viewModel.Export(output, ExportParts.Pdf, [], DateTime.Now, "0.9.0-test"));
        Assert.Equal(0, output.Length);
    }

    // The PDF box follows the licence while the popup is open.
    [Fact]
    public void ThePopupUnticksThePdfWhenTheLicenceIsRemoved()
    {
        var (viewModel, entitlements) = PdfViewModel();
        Assert.Equal(UnlockResult.Unlocked, entitlements.Unlock(TestEmail, TestCode));
        viewModel.Load(Desk, monitors: []);
        var options = new ExportOptions(viewModel);
        Assert.True(options.IncludePdf);

        entitlements.Remove();

        Assert.False(options.PdfAvailable);
        Assert.False(options.IncludePdf);
        options.Close();
    }

    [Fact]
    public void TheLogAloneIsWrittenAsText()
    {
        var viewModel = NewViewModel();
        viewModel.Load(Desk, monitors: []);
        using var output = new MemoryStream();

        viewModel.Export(output, ExportParts.Log, [], new DateTime(2026, 11, 13, 9, 30, 0), "0.9.0-test");

        Assert.Contains("Tree:", System.Text.Encoding.UTF8.GetString(output.ToArray()));
    }

    // #229: the company logo, or the name when there is no logo, at the right end of the top bar, only while unlocked.
    [Fact]
    public void TheTopBarBrandingFollowsTheNameTheLogoAndTheUnlock()
    {
        var folder = Directory.CreateTempSubdirectory("usbhelper-top-bar-tests-").FullName;
        try
        {
            var log = new EventLog();
            var settings = SettingsViewModel.Load(new SettingsFile(Path.Combine(folder, "USB-helper", "settings.json")), log);
            var entitlements = new CodeEntitlements(TestKeys, settings, log);
            var viewModel = new MainViewModel(new ComputerIdentity(null, null), log: log, settings: settings, entitlements: entitlements);
            var changed = new List<string?>();
            viewModel.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

            // Neither set: nothing shows.
            Assert.False(viewModel.ShowsBranding);
            Assert.Null(viewModel.BrandingName);
            Assert.Null(viewModel.BrandingLogo);

            // Locked: the name is kept but not shown.
            settings.CompanyName = "Acme AB";
            Assert.False(viewModel.ShowsBranding);
            Assert.Null(viewModel.BrandingName);

            entitlements.Unlock(TestEmail, TestCode);
            Assert.True(viewModel.ShowsBranding);
            Assert.Equal("Acme AB", viewModel.BrandingName);
            Assert.Null(viewModel.BrandingLogo);
            Assert.Contains(nameof(MainViewModel.BrandingName), changed);
            Assert.Contains(nameof(MainViewModel.ShowsBranding), changed);

            // A logo: only the logo, never both.
            changed.Clear();
            settings.ImportLogo(TestImages.HalfRed(folder, "logo.png", SKEncodedImageFormat.Png));
            Assert.True(viewModel.ShowsBranding);
            Assert.Equal(Path.Combine(folder, "USB-helper", "branding", "logo-64.png"), viewModel.BrandingLogo);
            Assert.Null(viewModel.BrandingName);
            Assert.Contains(nameof(MainViewModel.BrandingLogo), changed);
            Assert.Contains(nameof(MainViewModel.BrandingName), changed);

            // No name: still the logo.
            settings.CompanyName = "";
            Assert.True(viewModel.ShowsBranding);
            Assert.NotNull(viewModel.BrandingLogo);

            // Neither: hidden.
            changed.Clear();
            settings.RemoveLogo();
            Assert.False(viewModel.ShowsBranding);
            Assert.Null(viewModel.BrandingLogo);
            Assert.Null(viewModel.BrandingName);
            Assert.Contains(nameof(MainViewModel.ShowsBranding), changed);

            // The logo removed: the name comes back.
            settings.CompanyName = "Acme AB";
            Assert.True(viewModel.ShowsBranding);
            Assert.Equal("Acme AB", viewModel.BrandingName);

            // Locked again: hidden although a name is set.
            changed.Clear();
            entitlements.Remove();
            Assert.False(viewModel.ShowsBranding);
            Assert.Null(viewModel.BrandingName);
            Assert.Contains(nameof(MainViewModel.ShowsBranding), changed);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}

public class LogViewModelTests
{
    private static UsbNode Device(string id) => new(id, UsbNodeKind.Device, id, []);

    private static UsbNode Port(string hubId, int number, UsbNode? child) =>
        new($"{hubId}|port{number}", UsbNodeKind.Port, $"Port {number}", child == null ? [] : [child]) { PortNumber = number };

    private static UsbNode Hub(string id, params UsbNode?[] ports) =>
        new(id, UsbNodeKind.Hub, id, ports.Select((child, index) => Port(id, index + 1, child)).ToList());

    private static readonly IReadOnlyList<UsbNode> Desk =
        [new UsbNode("C1", UsbNodeKind.Controller, "Controller", [Hub("ROOT", Hub("HUB", Device("KEYBOARD"), null), Device("MOUSE"))])];

    // Platform "os-p" has no limits, so every limit is unknown while it is checked.
    private static MainViewModel NewViewModel(EventLog log)
    {
        var database = DatabaseFolder.Load("Dell Inc.", "Latitude 7450", status: "verified");
        return new MainViewModel(database, [], new ComputerIdentity("Dell Inc.", "Latitude 7450"), log: log);
    }

    [Fact]
    public void TheLogWindowListsEveryEntryNewestAtTheBottom()
    {
        var log = new EventLog();
        log.Add("Started");
        var viewModel = NewViewModel(log);

        viewModel.Load(Desk);
        viewModel.Apply([new UsbChange(UsbChangeKind.Removed, "ROOT", Port("ROOT", 2, null))]);
        viewModel.OperatingSystems.Platform().IsChecked = true;

        var page = new LogPage();
        Assert.Equal(log.Entries.SelectMany(entry => page.Add(entry.ToString())), viewModel.Log.Lines);
        Assert.Equal("Started", log.Entries[0].Text);
        Assert.Contains(log.Entries, entry => entry.Text.StartsWith("Database loaded: 2 platform profiles, 1 computer profiles, 1 guides", StringComparison.Ordinal));
        Assert.Contains(log.Entries, entry => entry.Text == "USB devices read: 1 controllers, 2 devices");
        Assert.Contains(log.Entries, entry => entry.Text == "Disconnected: MOUSE from Port 2 of ROOT");
        Assert.Contains(log.Entries, entry => entry.Text == "Profile checked: os-p");
        // Findings and the grouped results (#369) follow from the check.
        Assert.Equal("Profile checked: os-p", log.Entries.Last(entry => !entry.Text.StartsWith("Finding", StringComparison.Ordinal)
            && !entry.Text.StartsWith("Results: ", StringComparison.Ordinal)).Text);
    }

    [Fact]
    public void ACableMarkIsLogged()
    {
        var log = new EventLog();
        var viewModel = NewViewModel(log);
        viewModel.Load(Desk);
        var hub = viewModel.Roots[0].Children[0].Children[0].Children[0]; // host > USB port 1 > ROOT|port1 > HUB (#370).

        hub.MarkIndex = 2; // The menu's "+2 hubs (active extension)".

        Assert.Equal("HUB", hub.Id);
        Assert.Equal(CableMark.OfHubs(2), hub.Mark);
        Assert.Contains(log.Entries, entry => entry.Text == "Cable mark: +2 hubs (active extension) on the line to HUB");

        hub.MarkIndex = 0;

        Assert.Null(hub.Mark);
        Assert.Contains(log.Entries, entry => entry.Text == "Cable mark removed from the line to HUB");
    }

    [Fact]
    public void ExportWritesEveryEntryUnknownFindingsIncluded()
    {
        var log = new EventLog();
        var viewModel = NewViewModel(log);
        viewModel.Load(Desk);

        viewModel.OperatingSystems.Platform().IsChecked = true;

        var export = viewModel.Log.Export();
        Assert.Equal(log.Export(), export);
        Assert.Contains("Finding (no profile, unknown): ", export, StringComparison.Ordinal);
        Assert.Contains("Finding (os-p, unknown): ", export, StringComparison.Ordinal);
        Assert.Contains("USB devices read: 1 controllers", export, StringComparison.Ordinal);
        Assert.EndsWith(".txt", viewModel.Log.ExportFileName, StringComparison.Ordinal);
    }

    [Fact]
    public void WithoutADatabaseItsErrorsAreLogged()
    {
        var log = new EventLog();

        _ = new MainViewModel(null, [new DatabaseError("base.yaml", 2, "bad")], new ComputerIdentity(null, null), log: log);

        Assert.Equal(["Database not loaded: 1 errors", "Database error: base.yaml:2: bad"], log.Entries.Select(entry => entry.Text));
    }

    // #206: Refresh reads the tree again and keeps the log and the disconnected devices.
    [Fact]
    public void RefreshKeepsTheLogAndTheDisconnectedDevices()
    {
        var log = new EventLog();
        var viewModel = new MainViewModel(null, [], new ComputerIdentity(null, null), log: log);
        var asked = 0;
        viewModel.RefreshRequested += () => asked++;
        viewModel.Load(Desk, monitors: []);
        IReadOnlyList<UsbNode> mouseGone = [new UsbNode("C1", UsbNodeKind.Controller, "Controller", [Hub("ROOT", Hub("HUB", Device("KEYBOARD"), null), null)])];
        viewModel.Load(mouseGone, monitors: []);
        var entries = log.Entries.Count;

        viewModel.RequestRefresh(clearLog: false);

        Assert.Equal(1, asked);
        Assert.True(viewModel.IsLoading);
        Assert.Equal(entries + 1, log.Entries.Count);
        Assert.Equal("Refresh", log.Entries[^1].Text);
        viewModel.Load(mouseGone, monitors: []);
        Assert.Contains(viewModel.Disconnected, item => item.Text.Contains("MOUSE", StringComparison.Ordinal));
    }

    // #206: Refresh and clear log is a fresh start: an empty log and no disconnected devices.
    [Fact]
    public void RefreshAndClearLogStartsAFreshSession()
    {
        var log = new EventLog();
        var viewModel = new MainViewModel(null, [], new ComputerIdentity(null, null), log: log);
        var asked = 0;
        viewModel.RefreshRequested += () => asked++;
        viewModel.Load(Desk, monitors: []);
        IReadOnlyList<UsbNode> mouseGone = [new UsbNode("C1", UsbNodeKind.Controller, "Controller", [Hub("ROOT", Hub("HUB", Device("KEYBOARD"), null), null)])];
        viewModel.Load(mouseGone, monitors: []);
        Assert.NotEmpty(viewModel.Disconnected);

        viewModel.RequestRefresh(clearLog: true);

        Assert.Equal(1, asked);
        Assert.Equal(["Refresh: log and disconnected devices cleared"], log.Entries.Select(entry => entry.Text));
        viewModel.Load(mouseGone, monitors: []);
        Assert.Empty(viewModel.Disconnected);
    }

    // #653: a refresh is a labelled line on the aliveness strip; one the app starts itself is not.
    [Theory]
    [InlineData(false, true, "Refresh")]
    [InlineData(true, true, "Refresh and clear")]
    [InlineData(false, false, null)]
    public void ARefreshIsShownOnTheStrip(bool clearLog, bool logged, string? label)
    {
        var viewModel = new MainViewModel(null, [], new ComputerIdentity(null, null), log: new EventLog());
        viewModel.RefreshRequested += () => { };
        viewModel.Load(Desk, monitors: []);

        viewModel.RequestRefresh(clearLog, logged);

        Assert.Equal(label == null ? Array.Empty<string>() : new[] { label }, viewModel.Aliveness.Trace.Switches.Select(mark => mark.Name));
    }

    // #714: every user action is one log line and the same text as a label on the aliveness strip.
    [Fact]
    public void AUserActionIsALogLineAndALabelOnTheStrip()
    {
        var log = new EventLog();
        var viewModel = new MainViewModel(null, [], new ComputerIdentity(null, null), log: log);

        viewModel.Opened("Settings");
        viewModel.Closed("Settings");

        string[] expected = ["Opened Settings", "Closed Settings"];
        Assert.Equal(expected, viewModel.Aliveness.Trace.Switches.Select(mark => mark.Name));
        Assert.Equal(expected, log.Entries.TakeLast(2).Select(entry => entry.Text));
    }

    // #714: commands, settings, unlock and the tests give one log line each, with the same text on the strip.
    [Fact]
    public void EveryKindOfUserActionMatchesOnTheStripAndInTheLog()
    {
        var log = new EventLog();
        var viewModel = new MainViewModel(null, [], new ComputerIdentity(null, null), log: log);
        viewModel.Load(Desk, monitors: []);
        var before = log.Entries.Count;

        viewModel.CopyTreeCommand.Execute(null);
        viewModel.Log.Saved();
        viewModel.Settings.CheckForUpdatesAtStart = !viewModel.Settings.CheckForUpdatesAtStart;
        viewModel.Settings.CheckForUpdatesAtStart = viewModel.Settings.CheckForUpdatesAtStart; // no change, no line
        viewModel.Unlock.Email = "a@b.c";
        viewModel.Unlock.Code = "nope";
        viewModel.Unlock.UnlockCommand.Execute(null);
        viewModel.Tests.Speed = true;
        viewModel.Tests.Reconnects = false;
        viewModel.Tests.StartCommand.Execute(null);
        viewModel.Tests.StopCommand.Execute(null);

        var logged = log.Entries.Skip(before).Select(entry => entry.Text).ToList();
        Assert.Equal(logged, viewModel.Aliveness.Trace.Switches.Select(mark => mark.Name));
        Assert.Equal(6, logged.Count);
        Assert.Equal("Copied the tree and verdict", logged[0]);
        Assert.Equal("Saved the log", logged[1]);
        Assert.StartsWith("Setting changed: Check for updates at start, ", logged[2]);
        Assert.Equal("Unlock code refused", logged[3]);
        Assert.DoesNotContain(logged, text => text.Contains("nope", StringComparison.Ordinal));
        Assert.Equal(["Tests started: Speed", "Tests stopped after 0:00"], logged[4..6]);
        Assert.All(viewModel.Aliveness.Trace.Switches, mark => Assert.False(mark.Restarts));
    }

    // #206: the log window follows a cleared log.
    [Fact]
    public void TheLogWindowEmptiesWhenTheLogIsCleared()
    {
        var log = new EventLog();
        log.Add("Started");
        var window = new LogViewModel(log);

        log.Clear();
        log.Add("Refresh");

        Assert.EndsWith("  Refresh", window.Lines[^1], StringComparison.Ordinal);
        Assert.Equal(2, window.Lines.Count); // the date and the one line
    }

    // #206: a second refresh while the first one is still reading does nothing, so two reads never overlap.
    [Fact]
    public void ASecondRefreshWhileReadingIsIgnored()
    {
        var log = new EventLog();
        var viewModel = new MainViewModel(null, [], new ComputerIdentity(null, null), log: log);
        var asked = 0;
        viewModel.RefreshRequested += () => asked++;
        viewModel.Load(Desk, monitors: []);

        viewModel.RequestRefresh(clearLog: false);
        viewModel.RequestRefresh(clearLog: true);

        Assert.Equal(1, asked);
        Assert.Equal("Refresh", log.Entries[^1].Text);
    }
}
