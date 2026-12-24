using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;

namespace UsbHelper.App.Tests;

/// <summary>Behind a dialog the new design shows one still, soft picture of the page; never of the Tests tab, which can show a camera.</summary>
[Collection("Headless")]
public class BackdropTests
{
    [Fact]
    public async Task ADialogGetsASoftPageBehindItExceptOverTheTestsTab()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(() =>
        {
            var window = new MainWindow { Width = 1100, Height = 700 };
            window.Show();
            var shell = window.FindControl<DesignShell>("DesignRoot")!;
            var backdrop = window.FindControl<Panel>("BackdropLayer")!;
            shell.IsVisible = true;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            foreach (var (tab, expected) in new[] { (0, true), (1, false) })
            {
                shell.FindControl<TabControl>("Tabs")!.SelectedIndex = tab;
                var dialog = new InAppDialog { Title = "Test" };
                dialog.ShowDialog(window);
                Dispatcher.UIThread.RunJobs();
                Assert.Equal(expected, backdrop.IsVisible); // the headless platform draws no picture, only the layer shows

                dialog.Close();
                Dispatcher.UIThread.RunJobs();
                Assert.False(backdrop.IsVisible);
            }
            window.Close();
        }, CancellationToken.None);
    }
}
