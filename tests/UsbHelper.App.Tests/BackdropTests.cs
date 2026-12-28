using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;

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
                Assert.Equal(expected, backdrop.IsVisible);
                Assert.Equal(expected, window.FindControl<Image>("BackdropImage")!.Source != null);
                // Taking the picture must leave the page's shadows as they were.
                Assert.Contains(shell.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ContentPresenter>(), box => box.BoxShadow.Count > 0);

                dialog.Close();
                Dispatcher.UIThread.RunJobs();
                Assert.False(backdrop.IsVisible);
            }
            window.Close();
        }, CancellationToken.None);
    }

    // A popup that changes the page, such as ticking a system, shows the change behind it at once, not when it closes.
    [Fact]
    public async Task TheSoftPageIsDrawnAgainWhenThePageBehindItChanges()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(async () =>
        {
            var viewModel = new ViewModels.MainViewModel(
                UsbHelper.Core.Database.DatabaseFormats.Read(4, EmbeddedDatabase.Files()[4]), [], new UsbHelper.Core.Detection.ComputerIdentity("", "", Platform: "windows-intel"));
            viewModel.Load([]);
            var window = new MainWindow { DataContext = viewModel, Width = 1100, Height = 700 };
            window.Show();
            window.FindControl<DesignShell>("DesignRoot")!.IsVisible = true;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var picture = window.FindControl<Image>("BackdropImage")!;

            window.ShowBackdrop(true, dim: true);
            var first = picture.Source;
            Assert.NotNull(first);

            viewModel.OperatingSystems[0].IsChecked = !viewModel.OperatingSystems[0].IsChecked;
            await Task.Delay(300);
            Dispatcher.UIThread.RunJobs();

            Assert.NotSame(first, picture.Source);
            Assert.NotNull(picture.Source);
            window.Close();
        }, CancellationToken.None);
    }

}
