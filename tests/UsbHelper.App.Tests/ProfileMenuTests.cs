using UsbHelper.App.ViewModels;
using UsbHelper.Core.Database;
using UsbHelper.Core.Detection;

namespace UsbHelper.App.Tests;

/// <summary>The profile menu (#286): the guides on top, one at a time; below them a tick per chip, per operating system.</summary>
public class ProfileMenuTests
{
    private static readonly ComputerIdentity Identity = new("LENOVO", "21K5", Platform: "os-p");

    private static MainViewModel Window() => new(
        DatabaseFolder.Load("LENOVO", "21K5", "verified", guides: new Dictionary<string, (string, bool)>
        {
            ["pure"] = ("Pure", true),
            ["later"] = ("Later", false),
            ["alpha"] = ("Alpha", true),
        }),
        [], Identity);

    [Fact]
    public void UsbHelperIsPickedAtStartAndTheGuidesAreByName()
    {
        var window = Window();

        Assert.Equal(["Alpha", "Pure", "USB-Helper"], window.Guides.Select(option => option.Label));
        Assert.Equal(["USB-Helper"], window.Guides.Where(option => option.IsSelected).Select(option => option.Label));
        Assert.Equal("USB-Helper", window.Guide!.Name);
        Assert.Contains("USB-Helper", window.GuideText, StringComparison.Ordinal);
    }

    [Fact]
    public void PickingAGuideUnpicksTheOthers()
    {
        var window = Window();

        window.Guides.Single(option => option.Label == "Pure").IsSelected = true;

        Assert.Equal(["Pure"], window.Guides.Where(option => option.IsSelected).Select(option => option.Label));
        Assert.Equal("Pure", window.Guide!.Name);
        Assert.Contains("Pure", window.GuideText, StringComparison.Ordinal);
    }

    [Fact]
    public void TheMenuIsNamedAfterThePickedPhilosophy()
    {
        var window = Window();
        Assert.Equal("USB-Helper philosophy", window.ProfileMenuText);
        Assert.Contains("\"USB-Helper philosophy\"", window.NothingCheckedText, StringComparison.Ordinal);

        window.Guides.Single(option => option.Label == "Pure").IsSelected = true;
        Assert.Equal("Pure philosophy", window.ProfileMenuText);
        Assert.Contains("\"Pure philosophy\"", window.NothingCheckedText, StringComparison.Ordinal);

        window.Guides.Single(option => option.Label == "USB-Helper").IsSelected = true;
        Assert.Equal("USB-Helper philosophy", window.ProfileMenuText);
    }

    [Fact]
    public void ANameEndingInPhilosophyIsNotSaidTwice()
    {
        var window = new MainViewModel(
            DatabaseFolder.Load("LENOVO", "21K5", "verified", guides: new Dictionary<string, (string, bool)> { ["mine"] = ("My Philosophy", true) }),
            [], Identity);

        window.Guides.Single(option => option.Label == "My Philosophy").IsSelected = true;

        Assert.Equal("My philosophy", window.ProfileMenuText);
        Assert.Equal("Judged by the My philosophy", window.GuideText);
        Assert.Equal("My", window.GuideName);
    }

    [Fact]
    public void AGuideThatIsNotSelectableIsHiddenAndCannotBePicked()
    {
        var window = Window();

        Assert.DoesNotContain(window.Guides, option => option.Label == "Later");
        Assert.Equal("USB-Helper", window.Guide!.Name);
    }

    [Fact]
    public void PickingAGuideLeavesTheOperatingSystemsTicked()
    {
        var window = Window();

        window.Guides.Single(option => option.Label == "Pure").IsSelected = true;

        Assert.True(window.OperatingSystems.Platform().IsChecked);
    }

    [Fact]
    public void ChipsAreGroupedByOperatingSystem()
    {
        var window = Window();

        var group = Assert.Single(window.PlatformGroups);
        Assert.Equal("os", group.Name);
        Assert.Equal(["p", "Computer"], group.Chips.Select(chip => chip.ChipLabel));
        Assert.Same(window.OperatingSystems.Platform(), group.Chips[0]);
    }

    [Fact]
    public void TheRealDatabaseListsTheOperatingSystemsInMenuOrder()
    {
        var window = new MainViewModel(EmbeddedDatabaseTests.V3(), [], new ComputerIdentity("", "", Platform: "windows-intel"));

        Assert.Equal(["Windows", "macOS", "Ubuntu", "Debian", "iPhone and iPad", "Android"], window.PlatformGroups.Select(group => group.Name));
        Assert.Equal(["Intel", "AMD", "ARM"], window.PlatformGroups[0].Chips.Select(chip => chip.ChipLabel));
        // General-purpose guides first, then the ProAV ones, each by name (owner 2026-11-17). The hardware base (USB
        // Standard) is not a philosophy and is not in the menu (#660).
        Assert.DoesNotContain(window.Guides, option => option.Guide?.Id == Guide.BaseId);
        Assert.Equal(["Crestron", "Extron", "Ochno", "PureLink", "Unisynk", "USB-Helper"], window.Guides.Select(option => option.Label));
        Assert.Equal("USB-Helper", window.Guide!.Name);
        Assert.All(window.Guides, option => Assert.True(option.IsEnabled));
    }

    // Owner 2026-12-26: the HOST line says how many tiers the ticked systems add, the same number the rows show.
    [Theory]
    [InlineData("windows-intel", "HOST - Raw Tree", null)]
    [InlineData("macos-apple-silicon", "HOST - Raw Tree + OS Systems +1 Tier", "M-series +1")]
    [InlineData("macos-apple-silicon windows-arm", "HOST - Raw Tree + OS Systems +1 Tier", "M-series +1|ARM +1")]
    [InlineData("windows-arm linux-arm", "HOST - Raw Tree + OS Systems +1 Tier", "ARM +1")]
    [InlineData("macos-apple-silicon macos-a-series", "HOST - Raw Tree + OS Systems +2 Tiers", "M-series +1|A-series +2")]
    public void TheHostLineSaysWhatTheTickedSystemsAdd(string ticked, string text, string? tip)
    {
        var database = UsbHelper.Core.Database.DatabaseFormats.Read(6, EmbeddedDatabase.Files()[6]);
        var window = new MainViewModel(database, [], new ComputerIdentity("", "", Platform: "windows-intel"));
        window.Load([new UsbNode("C1", UsbNodeKind.Controller, "C1",
            [new UsbNode("ROOT", UsbNodeKind.Hub, "Root hub",
                [new UsbNode("P1", UsbNodeKind.Port, "Port 1", [new UsbNode("KEY", UsbNodeKind.Device, "Keyboard", [])]) { PortNumber = 1 }])])]);
        foreach (var option in window.OperatingSystems)
        {
            option.IsChecked = ticked.Split(' ').Contains(option.Profile.Id);
        }

        Assert.Equal(text, window.Roots[0].RowText);
        // The systems are listed in menu order.
        Assert.Equal(tip?.Split('|').Order(), window.Roots[0].HostTip?.Split(Environment.NewLine).Order());
    }

    // #390: the rules are the name's hover; a v3 guide has none, so no empty tooltip.
    [Fact]
    public void AV4GuideHasItsRulesAsTheHoverAndAV3GuideHasNone()
    {
        var v3 = new MainViewModel(EmbeddedDatabaseTests.V3(), [], new ComputerIdentity("", "", Platform: "windows-intel"));
        var v4 = new MainViewModel(UsbHelper.Core.Database.DatabaseFormats.Read(4, EmbeddedDatabase.Files()[4]), [], new ComputerIdentity("", "", Platform: "windows-intel"));

        Assert.All(v3.Guides, option => Assert.Null(option.Detail));
        Assert.StartsWith("Hubs in front: max 5", v4.Guides.Single(option => option.Guide?.Id == "ochno").Detail, StringComparison.Ordinal);
    }

    // #418, #453: an operating system the selected philosophy does not cover stays ticked and clickable, is left out of the
    // results and named in a note; it counts again under a philosophy that covers it. A switch reads the displays at most once.
    [Fact]
    public void APhilosophyJudgesOnlyTheOperatingSystemsItCoversAndShowsTheOthersGrey()
    {
        var files = EmbeddedDatabase.Files()[4].ToDictionary();
        // The newest version: older ones are kept beside it (#389).
        // Ochno, a published philosophy; Unisynk and PureLink may be drafts (not selectable).
        var ochno = files.Keys.Where(file => file.StartsWith("guides/ochno", StringComparison.Ordinal)).Order(StringComparer.Ordinal).Last();
        files[ochno] = System.Text.RegularExpressions.Regex.Replace(files[ochno], "^operating systems:.*\n", "",
            System.Text.RegularExpressions.RegexOptions.Multiline).Replace("\nproav: 1", "\noperating systems: windows, macos\nproav: 1", StringComparison.Ordinal);
        var reads = 0;
        var window = new MainViewModel(UsbHelper.Core.Database.DatabaseFormats.Read(4, files), [], new ComputerIdentity("", "", Platform: "windows-intel"),
            readMonitors: () => { reads++; return null; });
        window.Load([]);
        var linux = window.PlatformGroups.Single(group => group.Chips[0].Profile.Platform is "linux" or "debian"); // Debian until #554 is on the database branch.
        linux.ToggleAll.Execute(null);
        reads = 0;

        window.Guides.Single(option => option.Guide?.Id == "ochno").IsSelected = true;

        Assert.Equal(0, reads); // #453: a switch reuses the last display reading.
        Assert.All(linux.Chips, chip => Assert.True(chip.IsChecked));
        Assert.All(linux.Chips, chip => Assert.False(chip.IsCovered));
        Assert.NotEmpty(window.StatusRows);
        // #468: grey, with the note, never judged by the philosophy.
        Assert.All(window.StatusRows.Where(row => row.Label.Contains(linux.Name, StringComparison.OrdinalIgnoreCase)),
            row => Assert.Equal(StatusColors.Word(UsbHelper.Core.Diagnostics.StatusLabel.NotEnoughEvidence), row.Word));
        Assert.Contains(window.StatusRows, row => row.Label.Contains(linux.Name, StringComparison.OrdinalIgnoreCase));
        Assert.True(window.HasUncovered);
        Assert.Contains(linux.Name, window.UncoveredText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("is not defined in the Ochno philosophy", window.UncoveredText, StringComparison.Ordinal);
        // A newer database keeps the uncovered ticks and their note.
        window.ReplaceDatabase(UsbHelper.Core.Database.DatabaseFormats.Read(4, files), new UsbHelper.App.Update.DatabaseVersion(new string('b', 40), DateTimeOffset.UnixEpoch, BuiltIn: false));
        Assert.Contains(linux.Name, window.UncoveredText, StringComparison.OrdinalIgnoreCase);

        window.Guides.Single(option => option.Guide?.Id == "usb-helper").IsSelected = true;

        Assert.False(window.HasUncovered);
        Assert.Contains(window.StatusRows, row => row.Label.Contains(linux.Name, StringComparison.OrdinalIgnoreCase));
    }

    // The hover's last line names the philosophy's file and sign-off (#389).
    [Fact]
    public void AV4GuidesHoverNamesItsFileAndSignOff()
    {
        var window = new MainViewModel(UsbHelper.Core.Database.DatabaseFormats.Read(4, EmbeddedDatabase.Files()[4]), [], new ComputerIdentity("", "", Platform: "windows-intel"));
        var ochno = window.Guides.Single(option => option.Guide?.Id == "ochno");
        var file = ochno.Guide!.File[(ochno.Guide.File.LastIndexOf('/') + 1)..];

        // Every v4 file is signed off (#396).
        Assert.Contains($"\nOchno · {file} · {ochno.Guide.SignedOff!}\n", ochno.Detail, StringComparison.Ordinal);
    }

    // #295: clicking an operating system's name ticks all of its chips, and again unticks them all.
    [Fact]
    public void ClickingAnOperatingSystemTicksAllItsChips()
    {
        var window = Window();
        var group = Assert.Single(window.PlatformGroups);

        group.ToggleAll.Execute(null);

        Assert.All(group.Chips, chip => Assert.True(chip.IsChecked));

        group.ToggleAll.Execute(null);

        Assert.All(group.Chips, chip => Assert.False(chip.IsChecked));
    }

    // The guide's name in the status field links to its page when its file has one.
    [Fact]
    public void TheStatusFieldLinksTheGuidesPage()
    {
        var window = new MainViewModel(EmbeddedDatabaseTests.V3(), [], new ComputerIdentity("", "", Platform: "windows-intel"));

        Assert.False(window.HasGuideLink); // USB-Helper has no sources.
        Assert.Equal("Judged by the ", window.GuideTextBefore);
        Assert.Equal(" philosophy", window.GuideTextAfter);

        window.Guides.Single(option => option.Label == "Extron").IsSelected = true;

        Assert.True(window.HasGuideLink);
        Assert.Equal("Extron", window.GuideName);
        Assert.Equal("https://www.extron.com/article/usb-c-connectivity-for-pro-av", window.GuideLink!.ToString());
    }

    // Clicking an operating system's name judges the setup once for all of its chips, not once per chip.
    [Fact]
    public void ClickingAnOperatingSystemRefreshesOnce()
    {
        var log = new UsbHelper.Core.Diagnostics.EventLog();
        var window = new MainViewModel(DatabaseFolder.Load("LENOVO", "21K5", "verified"), [], Identity, log: log);
        var group = Assert.Single(window.PlatformGroups);
        var updates = 0;
        window.StatusRows.CollectionChanged += (_, e) => updates += e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Reset ? 1 : 0;

        group.ToggleAll.Execute(null);

        Assert.All(group.Chips, chip => Assert.True(chip.IsChecked));
        Assert.Equal(1, updates);
    }

    // Ubuntu and Debian became Linux (#516, #518): a remembered tick moves over; a removed system's tick is dropped.
    [Theory]
    [InlineData("ubuntu-intel", "linux-intel", true)]
    [InlineData("debian-arm", "linux-arm", true)]
    [InlineData("windows-intel", "windows-intel", true)]
    [InlineData("android-phone-qualcomm", "linux-arm", false)]
    [InlineData("ubuntu-intel", "linux-amd", false)]
    public void ARememberedTickMovesToLinux(string saved, string id, bool ticked) =>
        Assert.Equal(ticked, MainViewModel.WasChecked([saved], id));

    // #1223: reading the displays runs system_profiler on macOS; a tick must not wait for it.
    [Fact]
    public void ATickDoesNotReadTheDisplaysAgainButADisplayChangeDoes()
    {
        var reads = 0;
        var window = new MainViewModel(DatabaseFormats.Read(4, EmbeddedDatabase.Files()[4]), [], new ComputerIdentity("", "", Platform: "windows-intel"),
            () => { reads++; return []; });
        window.Load([]);
        var before = reads;

        var system = window.OperatingSystems[0];
        system.IsChecked = !system.IsChecked;
        window.IncludeThisComputer = true;
        Assert.Equal(before, reads);

        window.DisplaysChanged();
        Assert.Equal(before + 1, reads);
    }


    // #1223: a slow background read that finishes after a newer load must not bring its older displays back.
    [Fact]
    public async Task ASlowDisplayReadDoesNotReplaceANewerLoad()
    {
        using var gate = new ManualResetEventSlim(true);
        var window = new MainViewModel(DatabaseFormats.Read(4, EmbeddedDatabase.Files()[4]), [], new ComputerIdentity("", "", Platform: "windows-intel"),
            () =>
            {
                gate.Wait();
                return [new DisplayMonitor("OLD", "Old screen", MonitorOutput.DisplayPort)];
            });
        window.Load([], []);
        window.ReadsDisplaysInBackground = true;

        gate.Reset();
        window.DisplaysChanged();
        window.Load([], []);
        gate.Set();
        await window.DisplaysReread;

        Assert.DoesNotContain("Old screen", TreeText.Render(window.Roots[0]), StringComparison.Ordinal);
    }

}
