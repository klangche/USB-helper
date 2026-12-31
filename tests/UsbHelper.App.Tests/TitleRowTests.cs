using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Headless;
using Avalonia.Input;

namespace UsbHelper.App.Tests;

[Collection("Headless")]
public class TitleRowTests
{
    [Fact]
    public async Task FileAndHelpMoveIntoTheTitleRowAndClicksOnThemAreNotTheTitleBar()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(() =>
        {
            var window = new MainWindow();
            var menu = window.FindControl<DesignShell>("DesignRoot")!.FindControl<Menu>("MenuBar")!;

            window.UseTitleRow(true);
            window.UseTitleRow(true); // a second time moves nothing

            var row = window.FindControl<Border>("TitleRow")!;
            var host = window.FindControl<Panel>("TitleMenu")!;
            Assert.True(row.IsVisible);
            Assert.True(window.ExtendClientAreaToDecorationsHint);
            Assert.Same(menu, Assert.Single(host.Children));
            Assert.Equal(WindowDecorationsElementRole.TitleBar, WindowDecorationProperties.GetElementRole(row));
            Assert.Equal(WindowDecorationsElementRole.User, WindowDecorationProperties.GetElementRole(host));

            // The dialog layer does not reach the title row, so the menu itself is off under a modal dialog.
            var modal = new Panel { Classes = { InAppDialog.ModalClass } };
            window.Dialogs.Children.Add(modal);
            Assert.False(menu.IsEnabled);
            window.Dialogs.Children.Remove(modal);
            Assert.True(menu.IsEnabled);

            window.UseTitleRow(false);
            Assert.False(row.IsVisible);
            Assert.False(window.ExtendClientAreaToDecorationsHint);
            window.Close();
        }, CancellationToken.None);
    }
}
