using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;

namespace UsbHelper.App.Tests;

/// <summary>All five pages stand in the side menu, however small the window was when it opened (owner 2026-12-25: Settings was missing on a Mac).</summary>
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
            Assert.All(Enumerable.Range(0, 5), page => Assert.NotNull(nav.ContainerFromIndex(page)));
            Assert.IsNotType<VirtualizingStackPanel>(nav.ItemsPanelRoot);
            window.Height = 700;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Assert.All(Enumerable.Range(0, 5), page => Assert.True(nav.ContainerFromIndex(page)!.IsEffectivelyVisible));
            window.Close();
        }, CancellationToken.None);
    }
}
