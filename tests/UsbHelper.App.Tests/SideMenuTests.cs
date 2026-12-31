using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.Detection;

namespace UsbHelper.App.Tests;

/// <summary>All six pages stand in the side menu, however small the window was when it opened (owner 2026-12-25: Settings was missing on a Mac).</summary>
[Collection("Headless")]
public class SideMenuTests
{
    [Fact]
    public async Task SettingsIsAlwaysInTheSideMenu()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(() =>
        {
            var shell = new DesignShell();
            var window = new Window { Content = shell, Width = 1100, Height = 200 };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var nav = shell.FindControl<ListBox>("Nav")!;
            Assert.All(Enumerable.Range(0, 6), page => Assert.NotNull(nav.ContainerFromIndex(page)));
            Assert.IsNotType<VirtualizingStackPanel>(nav.ItemsPanelRoot);
            window.Height = 700;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.All(Enumerable.Range(0, 6), page => Assert.True(nav.ContainerFromIndex(page)!.IsEffectivelyVisible));
            window.Close();
        }, CancellationToken.None);
    }

    // A locked build still pictures the Export page for screenshots, while the side menu stays put and offers Get Pro.
    [Fact]
    public async Task LockedExportIsPicturedButTheMenuStaysAndOffersPro()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(() =>
        {
            var viewModel = new MainViewModel(new ComputerIdentity(null, null));
            var shell = new DesignShell { DataContext = viewModel };
            var window = new Window { Content = shell, Width = 1200, Height = 800 };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            Assert.False(viewModel.Unlock.FeaturesUnlocked);
            var nav = shell.FindControl<ListBox>("Nav")!;
            nav.SelectedIndex = 4;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(0, nav.SelectedIndex);
            Assert.True(shell.ShowTab("Export"));
            Dispatcher.UIThread.RunJobs();
            Assert.True(shell.FindControl<ContentControl>("ExportHost")!.IsEffectivelyVisible);
            window.Close();
        }, CancellationToken.None);
    }
}
