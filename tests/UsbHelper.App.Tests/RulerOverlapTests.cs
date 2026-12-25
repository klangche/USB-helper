using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.Detection;

namespace UsbHelper.App.Tests;

/// <summary>The ruler's header takes no room above the tree, and covers no row's bar at the top (owner 2026-12-24).</summary>
[Collection("Headless")]
public class RulerOverlapTests
{
    [Fact]
    public async Task TheTreeStartsAtTheHeadersTopAndNoBarIsUnderIt()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(() =>
        {
            var viewModel = new MainViewModel(new ComputerIdentity(null, null));
            viewModel.Load([new UsbNode("C1", UsbNodeKind.Controller, "C1",
                [new UsbNode("ROOT", UsbNodeKind.Hub, "Root hub",
                    [new UsbNode("P1", UsbNodeKind.Port, "Port 1",
                        [new UsbNode("CAM", UsbNodeKind.Device, "Camera", []) { DeviceKind = UsbDeviceKind.Camera }]) { PortNumber = 1 }])])]);
            var shell = new DesignShell { DataContext = viewModel };
            var window = new Window { Content = shell, Width = 1200, Height = 800 };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var area = window.GetVisualDescendants().OfType<TreeArea>().First(each => each.IsEffectivelyVisible);
            var head = area.GetVisualDescendants().OfType<TierBar>().Single(bar => bar.IsHeader);
            var tree = area.GetVisualDescendants().OfType<TreeView>().First();
            head.Lines = [new RulerLine(4, false, "M"), new RulerLine(5, false, null)]; // the tallest header: three icons
            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();

            double Top(Visual of) => of.TranslatePoint(default, window)!.Value.Y;
            Assert.True(head.IsVisible);
            Assert.Equal(Top(tree), Top(head), 1);
            var bars = area.GetVisualDescendants().OfType<TierBar>().Where(bar => !bar.IsHeader && bar.IsEffectivelyVisible && bar.Tier != null).ToList();
            Assert.NotEmpty(bars);
            Assert.All(bars, bar => Assert.True(Top(bar) + (bar.Bounds.Height / 2) > Top(head) + head.Bounds.Height, "a bar lies under the header"));
            window.Close();
        }, CancellationToken.None);
    }
}
