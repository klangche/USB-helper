using System.Reflection;
using System.Xml.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using UsbHelper.App.Resources;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.Detection;
using InputKey = Avalonia.Input.Key;

namespace UsbHelper.App.Tests;

public class MenuTests
{
    private static readonly XNamespace Avalonia = "https://github.com/avaloniaui";

    // Records what the window was asked to do.
    private sealed class FakeWindow : IMainWindowActions
    {
        public List<string> Calls { get; } = [];

        public void ExportLog() => Calls.Add(nameof(ExportLog));

        public void ShowAbout() => Calls.Add(nameof(ShowAbout));

        public void ShowCustomGuide(CustomGuideViewModel editor) => Calls.Add(nameof(ShowCustomGuide));

        public void ShowSettings() => Calls.Add(nameof(ShowSettings));

        public void ShowUnlock() => Calls.Add(nameof(ShowUnlock));

        public void Exit() => Calls.Add(nameof(Exit));

        public void CopyText(string text) => Calls.Add(nameof(CopyText));

        public void ExportSetup() => Calls.Add(nameof(ExportSetup));

        public void ShowLog() => Calls.Add(nameof(ShowLog));

        public void ConfirmRefresh() => Calls.Add(nameof(ConfirmRefresh));
    }

    private static MainViewModel Loaded(ComputerIdentity identity, IMainWindowActions window)
    {
        var viewModel = new MainViewModel(null, [], identity) { Window = window };
        viewModel.Load([], monitors: []);
        return viewModel;
    }

    private static readonly ComputerIdentity Known = new("LENOVO", "21K5");

    [Fact]
    public void EachMenuCommandAsksTheWindowForItsAction()
    {
        var window = new FakeWindow();
        var viewModel = Loaded(Known, window);

        viewModel.ExportLogCommand.Execute(null);
        viewModel.SettingsCommand.Execute(null);
        viewModel.AboutCommand.Execute(null);
        viewModel.ExitCommand.Execute(null);
        viewModel.CopyTreeCommand.Execute(null);
        viewModel.ExportSetupCommand.Execute(null);
        viewModel.ShowLogCommand.Execute(null);
        viewModel.UnlockCommand.Execute(null);

        Assert.Equal(["ExportLog", "ShowSettings", "ShowAbout", "Exit", "CopyText", "ExportSetup", "ShowLog", "ShowUnlock"], window.Calls);
    }

    [Fact]
    public void ExportProfileIsEnabledExactlyWhenTheButtonWasBefore()
    {
        var viewModel = new MainViewModel(null, [], Known) { Window = new FakeWindow() };
        var changed = 0;
        viewModel.ExportProfileCommand.CanExecuteChanged += (_, _) => changed++;
        Assert.False(viewModel.CanExport);
        Assert.False(viewModel.ExportProfileCommand.CanExecute(null)); // Still loading.

        viewModel.Load([], monitors: []);

        Assert.True(viewModel.CanExport);
        Assert.True(viewModel.ExportProfileCommand.CanExecute(null));
        Assert.True(changed > 0);
        // No manufacturer or model: no profile id, so no export.
        Assert.False(Loaded(new ComputerIdentity(null, "21K5"), new FakeWindow()).ExportProfileCommand.CanExecute(null));
    }

    // #189: the profile export sits last in the Simulate laptop drop-down (the old Known issues menu) and in the File menu.
    [Fact]
    public void TheSimulateLaptopDropDownEndsWithTheLaptopReportAndTheFileMenuKeepsIt()
    {
        var window = MainWindowXaml();
        var computers = window.Descendants(Avalonia + "DropDownButton")
            .Single(element => (string?)element.Attribute("Content") == "{x:Static res:Strings.Computers}");
        var items = computers.Descendants(Avalonia + "Flyout").Single().Elements().Single().Elements().ToList();
        // The laptops and machines with known issues scroll up and down only; one button reports a laptop last.
        Assert.Equal(["ScrollViewer", "Separator", "Button"], items.Select(element => element.Name.LocalName));
        Assert.Equal("Disabled", (string?)items[0].Attribute("HorizontalScrollBarVisibility"));
        Assert.Equal("{x:Static res:Strings.ExportProfile}", (string?)items[2].Attribute("Content"));
        Assert.Equal("{Binding ExportProfileCommand}", (string?)items[2].Attribute("Command"));
        Assert.Equal("{Binding ExportProfileCommand}", (string?)MenuItem(window, "MenuExportProfile").Attribute("Command"));
    }

    // "Report laptop" and "Submit bug or request" open the report popup with their type preselected.
    [Fact]
    public void TheReportCommandsOpenTheReportPopupWithTheirType()
    {
        var window = new LinkWindow();
        var viewModel = Loaded(new ComputerIdentity("LENOVO", "21K5", "Intel Core i7", "windows-intel", "PC-ROOM-12"), window);

        Assert.True(viewModel.ExportProfileCommand.CanExecute(null));
        viewModel.ExportProfileCommand.Execute(null);
        viewModel.SubmitBugCommand.Execute(null);

        Assert.Equal([ReportKind.NewMachine, ReportKind.Bug], window.Reports);
        Assert.False(Loaded(new ComputerIdentity(null, "21K5"), new FakeWindow()).ExportProfileCommand.CanExecute(null));
    }

    // The report zip holds report.json with the type and no machine name, next to the setup, tree, screenshot and log.
    [Fact]
    public void TheReportZipHoldsTheEvidenceAndTheFormIsPrefilled()
    {
        var viewModel = Loaded(new ComputerIdentity("LENOVO", "21K5", "Intel Core i7", "windows-intel", "PC-ROOM-12"), new LinkWindow());
        using var buffer = new MemoryStream();
        viewModel.WriteReportZip(buffer, ReportKind.WrongResult, "Limit too low", "notes here", [1, 2, 3], new DateTime(2026, 12, 15, 12, 0, 0));

        buffer.Position = 0;
        using var zip = new System.IO.Compression.ZipArchive(buffer);
        Assert.Equal(["setup.json", "tree.txt", "screenshot.png", "log.txt", "report.json"], zip.Entries.Select(entry => entry.FullName).ToArray());
        using var json = System.Text.Json.JsonDocument.Parse(new StreamReader(zip.GetEntry("report.json")!.Open()).ReadToEnd());
        Assert.Equal("wrong-result", json.RootElement.GetProperty("type").GetString());
        Assert.Equal("Limit too low", json.RootElement.GetProperty("title").GetString());
        Assert.Equal("21K5", json.RootElement.GetProperty("computer").GetProperty("model").GetString());
        Assert.DoesNotContain("PC-ROOM-12", json.RootElement.GetRawText(), StringComparison.Ordinal);
        // The proof is inside the file, and a laptop report carries the same text in the form (owner 2026-12-17).
        var proof = json.RootElement.GetProperty("proof").GetString()!;
        Assert.StartsWith("System: ", proof, StringComparison.Ordinal);
        Assert.Contains("&proof=", viewModel.ReportLink(ReportKind.NewMachine, "Mine").AbsoluteUri, StringComparison.Ordinal);
        Assert.DoesNotContain("&proof=", viewModel.ReportLink(ReportKind.Bug, "Crash").AbsoluteUri, StringComparison.Ordinal);

        var url = viewModel.ReportLink(ReportKind.Bug, "Crash").AbsoluteUri;
        Assert.StartsWith("https://github.com/klangche/USB-helper/issues/new?template=report.yml&title=", url, StringComparison.Ordinal);
        Assert.Contains("&type=bug&model=LENOVO%2021K5&platform=windows-intel%2C%20Intel%20Core%20i7&version=", url, StringComparison.Ordinal);
    }

    // Records what was copied and which links were opened (#487).
    private sealed class LinkWindow : IMainWindowActions
    {
        public List<string> Copied { get; } = [];

        public List<Uri> Opened { get; } = [];

        public void CopyText(string text) => Copied.Add(text);

        public List<ReportKind> Reports { get; } = [];

        public void OpenLink(Uri url) => Opened.Add(url);

        public void ShowReport(ReportKind kind) => Reports.Add(kind);

        public void ExportLog() { }

        public void ShowAbout() { }

        public void ShowCustomGuide(CustomGuideViewModel editor) { }

        public void ShowSettings() { }

        public void ShowUnlock() { }

        public void Exit() { }

        public void ExportSetup() { }

        public void ConfirmRefresh() { }
    }

    // #199: the room or system name field uses PlaceholderText; Watermark is obsolete in Avalonia (AVLN5001).
    [Fact]
    public void TheRoomNameFieldUsesPlaceholderText()
    {
        var box = Xaml("ExportWindow.axaml").Descendants(Avalonia + "TextBox").Single(element => (string?)element.Attribute("Text") == "{Binding Name}");
        Assert.Equal("{x:Static res:Strings.RoomName}", (string?)box.Attribute("PlaceholderText"));
        Assert.Null(box.Attribute("Watermark"));
    }

    // #206: F5 and File > Refresh both ask the window, which then asks the user what to clear. The Refresh button left
    // the top bar (owner order 2026-11-17).
    [Fact]
    public void F5AndTheMenuItemAskTheWindow()
    {
        var window = MainWindowXaml();
        var f5 = window.Descendants(Avalonia + "KeyBinding").Single(element => (string?)element.Attribute("Gesture") == "F5");
        Assert.Equal("{Binding RefreshCommand}", (string?)f5.Attribute("Command"));
        Assert.Equal("{Binding RefreshCommand}", (string?)MenuItem(window, "MenuRefresh").Attribute("Command"));
        Assert.DoesNotContain(window.Descendants(Avalonia + "Button"), element => (string?)element.Attribute("Content") == "{x:Static res:Strings.Refresh}");

        var fake = new FakeWindow();
        Loaded(Known, fake).RefreshCommand.Execute(null);
        Assert.Equal(["ConfirmRefresh"], fake.Calls);
    }

    // Owner order 2026-11-17: on the right of the top bar, from the left, PDF, Export, Log, Unlock. They are docked to
    // the right, so the file lists them from the right edge inwards.
    [Fact]
    public void TheRightHandButtonsAreExportOverview()
    {
        var docked = MainWindowXaml().Descendants(Avalonia + "Button")
            .Where(element => (string?)element.Attribute(Avalonia + "DockPanel.Dock") == "Right" || (string?)element.Attribute("DockPanel.Dock") == "Right")
            .Select(element => (string?)element.Attribute("Content")).Take(2).ToList(); // The top bar comes first in the file.

        Assert.Equal(["{x:Static res:Strings.Export}", "{x:Static res:Strings.OverviewButton}"], docked);
    }

    // #189: the toolbar button says "Export" and makes the full setup export, like File > Export full setup.
    [Fact]
    public void TheToolbarExportButtonMakesTheFullSetupExport()
    {
        var window = MainWindowXaml();
        var buttons = window.Descendants(Avalonia + "Button").Where(element => !element.Ancestors(Avalonia + "DropDownButton").Any()).ToList();
        var export = buttons.Single(element => (string?)element.Attribute("Content") == "{x:Static res:Strings.Export}");
        Assert.Equal("{Binding ExportSetupCommand}", (string?)export.Attribute("Command"));
        Assert.DoesNotContain(buttons, element => (string?)element.Attribute("Command") == "{Binding ExportProfileCommand}");
        Assert.Equal("{Binding ExportSetupCommand}", (string?)MenuItem(window, "MenuExportSetup").Attribute("Command"));
    }

    // The export popup keeps its height while open: on macOS a dialog that grew or shrank took clicks at the wrong place,
    // and its Save and Cancel buttons stopped working. No line may appear, disappear or wrap.
    [Fact]
    public void TheExportPopupNeverChangesItsHeight()
    {
        var popup = Xaml("ExportWindow.axaml");

        Assert.DoesNotContain(popup.DescendantsAndSelf(), element => element.Attribute("IsVisible") != null);
        Assert.DoesNotContain(popup.DescendantsAndSelf(), element => (string?)element.Attribute("TextWrapping") == "Wrap");
    }

    // The log window left the top bar: File > Show log opens it, on the Mac too.
    [Fact]
    public void ShowLogIsInTheFileMenu()
    {
        Assert.Equal("{Binding ShowLogCommand}", (string?)MenuItem(MainWindowXaml(), "MenuShowLog").Attribute("Command"));
        AvaloniaUiThread.Run(() =>
        {
            var viewModel = Loaded(Known, new FakeWindow());
            var file = MacNativeMenu.Create(viewModel).Items.OfType<NativeMenuItem>().First().Menu!.Items.OfType<NativeMenuItem>();
            Assert.Same(viewModel.ShowLogCommand, file.Single(entry => entry.Header == "Show log").Command);
        });
    }

    [Fact]
    public void TheMacMenuBarHasFileAndHelpOnlyWithoutAccessKeysEditOrExit() => AvaloniaUiThread.Run(() =>
    {
        var viewModel = Loaded(Known, new FakeWindow());
        var menu = MacNativeMenu.Create(viewModel);

        var top = menu.Items.OfType<NativeMenuItem>().ToList();
        Assert.Equal(["File", MacNativeMenu.HelpTitle], top.Select(item => item.Header));
        List<string> Headers(int index) => top[index].Menu!.Items.OfType<NativeMenuItem>().Select(item => item.Header!).ToList();
        Assert.Equal(["Refresh...", "-", "Report laptop...", "Submit bug or request...", "Export log...", "Export...", "Show log", "-", "Copy tree as text", "-", "Settings..."], Headers(0));
        Assert.Equal(["Check for updates", "-", "Unlock...", "About USB-helper"], Headers(1));
        // #238: Help > Unlock... opens the unlock popup.
        var unlock = top[1].Menu!.Items.OfType<NativeMenuItem>().Single(item => item.Header == "Unlock...");
        Assert.Same(viewModel.UnlockCommand, unlock.Command);
    });

    // #245: a native menu item checks its command on Avalonia's UI thread and waits for it there. Built from a thread that
    // is not the UI thread, while the UI thread was a test thread that never ran its dispatcher, it hung the test run.
    [Fact]
    public async Task TheMacMenuBarIsBuiltFromAnyThreadWithoutHanging()
    {
        _ = Dispatcher.UIThread; // Claims the UI thread now, unless a thread already has.
        var built = Task.Factory.StartNew(
            () => AvaloniaUiThread.Run(() => Assert.Equal(2, MacNativeMenu.Create(Loaded(Known, new FakeWindow())).Items.Count)),
            TaskCreationOptions.LongRunning);

        await built.WaitAsync(TimeSpan.FromSeconds(30)); // Throws TimeoutException if it hangs.
    }

    [Fact]
    public void TheMacHelpMenuIsNotNamedExactlyHelpSoMacOsAddsNoSearchField()
    {
        Assert.NotEqual("Help", MacNativeMenu.HelpTitle);
        Assert.Equal("Help", MacNativeMenu.HelpTitle.TrimEnd('\u200B'));
    }

    [Fact]
    public void TheMacAppMenuHasQuitOnlyEvenWhenAvaloniaAddedItsOwnFirst()
    {
        var app = new Avalonia.Application();
        // What Avalonia.Native does while the platform starts.
        NativeMenu.SetMenu(app, [new NativeMenuItem("About Avalonia")]);

        MacNativeMenu.SetAppMenu(app, () => { });

        var item = Assert.IsType<NativeMenuItem>(Assert.Single(NativeMenu.GetMenu(app)!.Items));
        Assert.Equal("Quit USB-helper", item.Header);
        Assert.Equal(new KeyGesture(InputKey.Q, KeyModifiers.Meta), item.Gesture);
    }

    [Fact]
    public void TheWindowMenuStaysInTheWindowXaml()
    {
        // The window menu is hidden only on macOS, in code; the Windows XAML keeps it visible.
        var menu = MainWindowXaml().Descendants(Avalonia + "Menu").Single();
        Assert.Null(menu.Attribute("IsVisible"));
    }

    [Fact]
    public void TheMenuHasFileAndHelpWithTheirItems()
    {
        var menu = MainWindowXaml().Descendants(Avalonia + "Menu").Single();
        var top = menu.Elements(Avalonia + "MenuItem").Select(Key).ToList();
        // No Edit menu, as on macOS (#179): "Copy tree as text" was its only item, so it sits in File.
        Assert.Equal(["MenuFile", "MenuHelp"], top);
        Assert.Equal(["MenuRefresh", "MenuExportProfile", "MenuSubmitBug", "MenuExportLog", "MenuExportSetup", "MenuShowLog", "MenuCopyTree", "MenuSettings", "MenuExit"], Items(menu, "MenuFile"));
        Assert.Equal("{Binding CopyTreeCommand}", (string?)MenuItem(MainWindowXaml(), "MenuCopyTree").Attribute("Command"));
        Assert.Equal(["MenuCheckForUpdates", "MenuUnlock", "MenuAbout"], Items(menu, "MenuHelp"));
        Assert.Equal("{Binding UnlockCommand}", (string?)MenuItem(MainWindowXaml(), "MenuUnlock").Attribute("Command"));
    }

    [Fact]
    public void SettingsOpensTheSettingsWindow()
    {
        var item = MenuItem(MainWindowXaml(), "MenuSettings");
        Assert.Equal("{Binding SettingsCommand}", (string?)item.Attribute("Command"));
        Assert.Null(item.Attribute("IsEnabled"));
    }

    [Fact]
    public void CheckForUpdatesRunsTheUpdateCheckWhereTheAppHasOne()
    {
        // Update is null on unsupported systems and in the Store app, which the Store updates (#721): the item and the
        // separator below it are hidden there.
        var item = MenuItem(MainWindowXaml(), "MenuCheckForUpdates");
        Assert.Equal("{Binding Update.CheckNow}", (string?)item.Attribute("Command"));
        Assert.Equal("{Binding Update, Converter={x:Static ObjectConverters.IsNotNull}}", (string?)item.Attribute("IsVisible"));
        var separator = item.ElementsAfterSelf().First();
        Assert.Equal("Separator", separator.Name.LocalName);
        Assert.Equal("{Binding Update, Converter={x:Static ObjectConverters.IsNotNull}}", (string?)separator.Attribute("IsVisible"));
    }

    [Fact]
    public void EveryMenuItemHasItsOwnAccessKey()
    {
        var menu = MainWindowXaml().Descendants(Avalonia + "Menu").Single();
        AssertAccessKeys(menu.Elements(Avalonia + "MenuItem").Select(Key));
        foreach (var top in menu.Elements(Avalonia + "MenuItem"))
        {
            AssertAccessKeys(top.Elements(Avalonia + "MenuItem").Select(Key));
        }
        // #688: the same Help menu once unlocked.
        AssertAccessKeys(Items(menu, "MenuHelp").Select(key => key == "MenuUnlock" ? "MenuLicense" : key));
    }

    private static void AssertAccessKeys(IEnumerable<string> keys)
    {
        var accessKeys = keys.Select(key =>
        {
            var text = Strings.ResourceManager.GetString(key, Strings.Culture);
            Assert.NotNull(text);
            var index = text.IndexOf('_');
            Assert.True(index >= 0 && index < text.Length - 1, $"{key}: \"{text}\" has no access key");
            return char.ToUpperInvariant(text[index + 1]);
        }).ToList();
        Assert.Equal(accessKeys.Count, accessKeys.Distinct().Count());
    }

    [Fact]
    public void AboutShowsTheRunningVersion()
    {
        var running = typeof(MainViewModel).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!
            .InformationalVersion.Split('+')[0];
        var about = new AboutViewModel();
        Assert.Equal(running, about.Version);
        Assert.Contains(running, about.VersionText);
    }

    [Fact]
    public void AboutNamesTheLicenseTheIconAttributionAndTheRepository()
    {
        var about = new AboutViewModel();
        Assert.Equal("USB-helper", about.Name);
        Assert.Contains("MPL-2.0", about.License);
        Assert.Contains("Font Awesome", about.IconAttribution);
        Assert.Contains("CC BY 4.0", about.IconAttribution);
        Assert.Contains("There is no USB 2.1", about.Quirks);
        Assert.Equal(new Uri("https://github.com/klangche/USB-helper"), about.Repository);
    }

    [Fact]
    public void AboutSupportIsComingSoonWithoutALink()
    {
        var note = new AboutViewModel().SupportNote;
        Assert.Contains("coming soon", note);
        Assert.DoesNotContain("http", note);
    }

    // #688: Help > Unlock... is bound, as it says License... once unlocked; it is MenuUnlock while locked.
    private static string Key(XElement item) =>
        (string?)item.Attribute("Header") == "{Binding Unlock.MenuText}" ? "MenuUnlock"
        : ((string?)item.Attribute("Header"))?.Replace("{x:Static res:Strings.", "").TrimEnd('}') ?? "";

    private static List<string> Items(XElement menu, string key) =>
        menu.Elements(Avalonia + "MenuItem").Single(item => Key(item) == key)
            .Elements(Avalonia + "MenuItem").Select(Key).ToList();

    private static XElement MenuItem(XElement window, string key) =>
        window.Descendants(Avalonia + "MenuItem").Single(item => Key(item) == key);

    private static XElement MainWindowXaml() => Xaml("MainWindow.axaml");

    private static XElement Xaml(string name)
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory != null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "src", "UsbHelper.App", name);
            if (File.Exists(candidate))
            {
                return XElement.Load(candidate);
            }
        }
        throw new FileNotFoundException(name);
    }
}
