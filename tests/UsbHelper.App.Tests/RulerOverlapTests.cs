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

    // With nothing connected the whole ruler is gone, numbers and limit lines; a device brings it back.
    [Fact]
    public async Task TheRulerIsHiddenWithNothingConnected()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(() =>
        {
            static IReadOnlyList<UsbNode> Read(params UsbNode[] on) => [new UsbNode("C1", UsbNodeKind.Controller, "C1",
                [new UsbNode("ROOT", UsbNodeKind.Hub, "Root hub", [new UsbNode("P1", UsbNodeKind.Port, "Port 1", on) { PortNumber = 1 }])])];
            var viewModel = new MainViewModel(new ComputerIdentity(null, null));
            viewModel.Load(Read());
            var window = new Window { Content = new DesignShell { DataContext = viewModel }, Width = 1200, Height = 800 };
            window.Show();
            var camera = new UsbNode("CAM", UsbNodeKind.Device, "Camera", []);
            TreeArea Area()
            {
                Dispatcher.UIThread.RunJobs();
                return window.GetVisualDescendants().OfType<TreeArea>().First(each => each.IsEffectivelyVisible);
            }
            // The class on the tree's grid fades the bars, so it is what is checked after a change: the fade takes time.
            bool Hidden() => Area().GetVisualDescendants().OfType<TierBar>().First(bar => bar.IsHeader)
                .FindAncestorOfType<Grid>()!.Classes.Contains("nobars");

            var bars = Area().GetVisualDescendants().OfType<TierBar>().ToList();
            Assert.Contains(bars, bar => bar.IsHeader);
            Assert.All(bars, bar => Assert.Equal(0, bar.Opacity));
            Assert.True(Hidden());
            viewModel.Load(Read(camera));
            Assert.False(Hidden());
            viewModel.Load(Read()); // Only the disconnected row is left.
            Assert.True(Hidden());
            window.Close();
        }, CancellationToken.None);
    }
}
