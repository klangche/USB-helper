using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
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

        next.ChooseUsage(AppSettings.FullUsage);

        Assert.True(next.IncludeThisComputer);
        Assert.Equal(ProAvSystems, Ticked(next));
        next = Loaded(settings, firstStart: false);
        Assert.True(next.IncludeThisComputer);
        Assert.Equal(ProAvSystems, Ticked(next));

        // A setup of the user's own that matches no picture is kept when the popup is closed.
        next.IncludeThisComputer = false;
        next.OperatingSystems.First(option => option.Profile.Id == "windows-amd").IsChecked = false;
        var own = Ticked(next);
        next.ChooseUsage(null);
        Assert.False(next.IncludeThisComputer);
        Assert.Equal(own, Ticked(next));
        next.ChooseUsage(AppSettings.PersonalUsage);

        // Closed from Settings: nothing changes.
        next.ChooseUsage(null);
        Assert.Equal(AppSettings.PersonalUsage, settings.Usage);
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

            foreach (var (button, usage) in new[] { ("ProAvButton", AppSettings.ProAvUsage), ("FullButton", AppSettings.FullUsage), ("PersonalButton", AppSettings.PersonalUsage) })
            {
                var shown = window.ShowWelcome();
                Dispatcher.UIThread.RunJobs();
                var dialog = Assert.Single(window.Dialogs.GetVisualDescendants().OfType<WelcomeWindow>());
                dialog.FindControl<Button>(button)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Dispatcher.UIThread.RunJobs();
                await shown;
                Assert.Equal(usage, settings.Usage);
            }
            window.Close();
            return true; // a result, so Dispatch waits for the whole of it
        }, CancellationToken.None);
    }
}
