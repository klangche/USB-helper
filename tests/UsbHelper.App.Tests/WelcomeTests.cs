using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using UsbHelper.App.Settings;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.Database;
using UsbHelper.Core.Detection;

namespace UsbHelper.App.Tests;

/// <summary>The first start measures this computer only and asks how the app is used (owner 2026-12-26).</summary>
[Collection("Headless")]
public class WelcomeTests
{
    private static MainViewModel Loaded(SettingsViewModel settings, bool firstStart)
    {
        var viewModel = new MainViewModel(new ComputerIdentity(null, null, "windows-intel"), settings: settings) { WelcomeAtStart = firstStart };
        viewModel.LoadDatabase(HardwareDatabase.Load(EmbeddedDatabaseTests.RepositoryDatabase()), []);
        return viewModel;
    }

    private static string[] Ticked(MainViewModel viewModel) =>
        [.. viewModel.OperatingSystems.Concat(viewModel.Computers).Where(option => option.IsChecked).Select(option => option.Profile.Id).Order()];

    private static readonly string[] ProAvSystems = ["macos-apple-silicon", "windows-amd", "windows-intel"];

    private static readonly string[] MixedSystems = ["macos-apple-silicon", "macos-intel", "windows-amd", "windows-intel"];

    [Fact]
    public void TheFirstStartMeasuresThisComputerOnlyAndClosingThePopupKeepsIt()
    {
        var settings = new SettingsViewModel();
        var viewModel = Loaded(settings, firstStart: true);

        Assert.True(viewModel.IncludeThisComputer);
        Assert.Empty(Ticked(viewModel));

        viewModel.ChooseUsage(null);

        Assert.False(viewModel.WelcomeAtStart);
        Assert.Equal(AppSettings.PersonalUsage, settings.Usage);
        Assert.True(viewModel.IncludeThisComputer);
        Assert.Empty(Ticked(viewModel));
    }

    [Fact]
    public void EachPictureSetsItsTicksAndTheyHoldAtTheNextStart()
    {
        var settings = new SettingsViewModel();
        var viewModel = Loaded(settings, firstStart: true);

        viewModel.ChooseUsage(AppSettings.ProAvUsage);

        Assert.False(viewModel.IncludeThisComputer);
        Assert.Equal(ProAvSystems, Ticked(viewModel));
        var next = Loaded(settings, firstStart: false);
        Assert.False(next.IncludeThisComputer);
        Assert.Equal(ProAvSystems, Ticked(next));

        next.ChooseUsage(AppSettings.PersonalUsage);

        Assert.True(next.IncludeThisComputer);
        Assert.Empty(Ticked(next));
        next = Loaded(settings, firstStart: false);
        Assert.True(next.IncludeThisComputer);
        Assert.Empty(Ticked(next));

        // Mixed: this computer measured and every Windows and Mac system, also at the next start.
        next.ChooseUsage(AppSettings.MixedUsage);
        Assert.True(next.IncludeThisComputer);
        Assert.Equal(MixedSystems, Ticked(next));
        Assert.Equal(AppSettings.MixedUsage, next.StartingPoint);
        next = Loaded(settings, firstStart: false);
        Assert.True(next.IncludeThisComputer);
        Assert.Equal(MixedSystems, Ticked(next));

        // A choice also unticks a simulated computer.
        next.Computers[0].IsChecked = true;
        Assert.Null(next.StartingPoint);
        next.ChooseUsage(AppSettings.PersonalUsage);
        Assert.Empty(Ticked(next));

        // Closed from Settings: nothing changes.
        next.ChooseUsage(null);
        Assert.Equal(AppSettings.PersonalUsage, settings.Usage);
    }

    [Fact]
    public async Task TheButtonPicturesLineUpAcrossTheCards()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(async () =>
        {
            var window = new MainWindow { DataContext = Loaded(new SettingsViewModel(), firstStart: false), Width = 1280, Height = 800 };
            window.Show();
            var shown = window.ShowWelcome();
            Dispatcher.UIThread.RunJobs();
            var dialog = window.Dialogs.GetVisualDescendants().OfType<WelcomeWindow>().Last();
            window.UpdateLayout();

            // Each kind of button picture stands at one height, also next to a card with a longer text.
            var tops = dialog.GetVisualDescendants().OfType<Border>().Where(border => border.Classes.Contains("preview"))
                .GroupBy(Grid.GetRow, border => Math.Round(border.TranslatePoint(default, dialog)!.Value.Y)).ToList();
            Assert.Equal(2, tops.Count);
            Assert.All(tops, row => Assert.Single(row.Distinct()));

            dialog.Close();
            Dispatcher.UIThread.RunJobs();
            await shown;
            window.Close();
            return true;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheButtonIsTheFirstOfTheTools()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(() =>
        {
            var button = new SettingsWindow().FindControl<Button>("WelcomeButton")!;
            var tools = (StackPanel)((StackPanel)button.Parent!).Parent!;
            Assert.Equal(Resources.Strings.SettingsTools, ((TextBlock)tools.Children[0]).Text);
            Assert.Same(button.Parent, tools.Children[1]);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ThePopupOutlinesTheCardInUse()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(async () =>
        {
            var viewModel = Loaded(new SettingsViewModel(), firstStart: true);
            var window = new MainWindow { DataContext = viewModel };
            window.Show();
            Dispatcher.UIThread.RunJobs();

            async Task<string[]> Outlined()
            {
                var shown = window.ShowWelcome();
                Dispatcher.UIThread.RunJobs();
                var dialog = window.Dialogs.GetVisualDescendants().OfType<WelcomeWindow>().Last(); // An earlier one may still be fading out.
                string[] outlined = [.. dialog.GetVisualDescendants().OfType<Button>()
                    .Where(button => button.IsVisible && button.Classes.Contains("chosen")).Select(button => button.Name!)];
                dialog.Close();
                Dispatcher.UIThread.RunJobs();
                await shown;
                return outlined;
            }

            Assert.Empty(await Outlined()); // The first start: nothing is chosen yet.
            Assert.Equal(["PersonalButton"], await Outlined());
            viewModel.ChooseUsage(AppSettings.ProAvUsage);
            Assert.Equal(["ProAvButton"], await Outlined());

            viewModel.ChooseUsage(AppSettings.MixedUsage);
            Assert.Equal(["MixedButton"], await Outlined());

            // Ticks of the user's own match no card.
            viewModel.IncludeThisComputer = false;
            Assert.Empty(await Outlined());
            window.Close();
            return true;
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ThePopupOpensFromSettingsAndAPictureChooses()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(async () =>
        {
            var settings = new SettingsViewModel();
            var window = new MainWindow { DataContext = new MainViewModel(new ComputerIdentity(null, null, null), settings: settings) };
            window.Show();
            Dispatcher.UIThread.RunJobs();

            foreach (var (button, usage) in new[] { ("ProAvButton", AppSettings.ProAvUsage), ("PersonalButton", AppSettings.PersonalUsage) })
            {
                var shown = window.ShowWelcome();
                Dispatcher.UIThread.RunJobs();
                var dialog = window.Dialogs.GetVisualDescendants().OfType<WelcomeWindow>().Last(); // An earlier one may still be fading out.
                dialog.FindControl<Button>(button)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Dispatcher.UIThread.RunJobs();
                await shown;
                Assert.Equal(usage, settings.Usage);
            }
            // A card goes back to Setup and bounces the status panel; closing does not.
            var shell = window.GetVisualDescendants().OfType<DesignShell>().Single();
            var tabs = shell.FindControl<TabControl>("Tabs")!;
            var rail = shell.FindControl<Border>("StatusRail")!;
            rail.Transitions = null;
            await Task.Delay(1500); // The bounce at the start is over.
            var widest = 0d;
            rail.PropertyChanged += (_, e) => widest = e.Property == Layoutable.WidthProperty ? Math.Max(widest, rail.Width) : widest;
            foreach (var (button, goesToSetup) in new (string?, bool)[] { (null, false), ("MixedButton", true), ("ProAvButton", true) })
            {
                Assert.True(shell.ShowTab("Settings"));
                Thread.Sleep(500); // Any earlier bounce is over.
                Dispatcher.UIThread.RunJobs();
                widest = 0;
                var shown = window.ShowWelcome();
                Dispatcher.UIThread.RunJobs();
                var dialog = window.Dialogs.GetVisualDescendants().OfType<WelcomeWindow>().Last(); // An earlier one may still be fading out.
                if (button == null)
                {
                    dialog.Close();
                }
                else
                {
                    dialog.FindControl<Button>(button)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
                Dispatcher.UIThread.RunJobs();
                await shown;
                for (var wait = 0; wait < (goesToSetup ? 300 : 30) && widest < 56; wait++)
                {
                    await Task.Delay(20);
                }
                Assert.Equal(goesToSetup ? 0 : 5, tabs.SelectedIndex);
                Assert.Equal(goesToSetup && !MotionPolicy.Reduced, widest > 44);
            }
            window.Close();
            return true; // a result, so Dispatch waits for the whole of it
        }, CancellationToken.None);
    }
}
