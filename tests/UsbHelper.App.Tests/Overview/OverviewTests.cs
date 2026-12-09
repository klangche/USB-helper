using SkiaSharp;
using UsbHelper.App.Overview;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.Detection;
using UsbHelper.Core.Diagnostics;

namespace UsbHelper.App.Tests.Overview;

// #694: the visual overview, the USB tree by tier.
public class OverviewTests
{
    private static UsbNode Device(string id) => new(id, UsbNodeKind.Device, id, []);

    private static UsbNode Port(string hubId, int number, UsbNode? child) =>
        new($"{hubId}|port{number}", UsbNodeKind.Port, $"Port {number}", child == null ? [] : [child]) { PortNumber = number };

    private static UsbNode Hub(string id, params UsbNode?[] ports) =>
        new(id, UsbNodeKind.Hub, id, ports.Select((child, index) => Port(id, index + 1, child)).ToList());

    // Controller > root hub > port 1: a hub with a keyboard; port 2: a camera. A Mac's controller reports its tier limit.
    private static OverviewNode Overview(int? tierLimit = null)
    {
        var root = Hub("ROOT", Hub("HUB", Device("KEYBOARD"), null), Device("CAMERA"));
        var viewModel = new MainViewModel(null, [], new ComputerIdentity("Apple Inc.", "MacBookPro18,2"), () => [], new EventLog());
        viewModel.Load([new UsbNode("C1", UsbNodeKind.Controller, "Controller", [root]) { TierLimit = tierLimit }]);
        return viewModel.Overview();
    }

    private static OverviewNode Named(OverviewNode root, string name) => root.All().Single(node => node.Name.StartsWith(name, StringComparison.Ordinal));

    [Fact]
    public void TheComputerIsTierOneAndEachHubAddsATier()
    {
        var root = Overview();

        Assert.Equal((OverviewNodeKind.Computer, 1, "Host"), (root.Kind, root.Tier, root.Name));
        Assert.Equal(2, Named(root, "HUB").Tier);
        Assert.Equal(3, Named(root, "KEYBOARD").Tier);
        Assert.Equal(2, Named(root, "CAMERA").Tier);
        Assert.Same(Named(root, "KEYBOARD"), Assert.Single(Named(root, "HUB").Children));
        Assert.DoesNotContain(root.All(), node => node.Kind == OverviewNodeKind.BuiltInHub);
    }

    // An M1 Max reports tier limit 6: one hub inside the computer, its own tier, and everything plugged in is one deeper.
    [Fact]
    public void AMacsHiddenHubIsItsOwnTier()
    {
        var root = Overview(tierLimit: 6);

        var builtIn = Assert.Single(root.Children);
        Assert.Equal((OverviewNodeKind.BuiltInHub, 2), (builtIn.Kind, builtIn.Tier));
        Assert.Equal(3, Named(root, "HUB").Tier);
        Assert.Equal(4, Named(root, "KEYBOARD").Tier);
        Assert.Equal(3, Named(root, "CAMERA").Tier);
        Assert.Equal(4, root.DeepestTier);
    }

    // Windows reports a hub built into the computer (on a port that is not user-connectable): it is the built-in hub's
    // tier, and the device on its external port is one deeper.
    [Fact]
    public void AHubWindowsReportsInsideTheComputerIsItsOwnTier()
    {
        var inside = Hub("INTERNAL", Device("WEBCAM"));
        inside = inside with { Children = [inside.Children[0] with { UserConnectable = true }] };
        var root = Hub("ROOT", inside);
        root = root with { Children = [root.Children[0] with { UserConnectable = false }] };
        var viewModel = new MainViewModel(null, [], new ComputerIdentity("Dell Inc.", "Latitude 7450"), () => [], new EventLog());
        viewModel.Load([new UsbNode("C1", UsbNodeKind.Controller, "Controller", [root])]);

        var overview = viewModel.Overview();

        var builtIn = Assert.Single(overview.Children);
        Assert.Equal((OverviewNodeKind.BuiltInHub, 2), (builtIn.Kind, builtIn.Tier));
        var webcam = Assert.Single(builtIn.Children);
        Assert.Equal(("WEBCAM", 3), (webcam.Name, webcam.Tier));
    }

    [Fact]
    public void TopToBottomPutsATierOnARowBelowTheOneBefore()
    {
        var root = Overview(tierLimit: 6);
        var points = OverviewLayout.Place(root, OverviewLayoutKind.TopToBottom, SKRect.Create(400, 400));

        foreach (var tier in root.All().GroupBy(node => node.Tier))
        {
            Assert.Single(tier.Select(node => points[node].Y).Distinct());
        }
        Assert.True(points[Named(root, "KEYBOARD")].Y > points[Named(root, "HUB")].Y);
        Assert.Equal(points[Named(root, "HUB")].X, points[Named(root, "KEYBOARD")].X); // A parent over its only child.
    }

    [Fact]
    public void LeftToRightPutsATierInAColumn()
    {
        var root = Overview();
        var points = OverviewLayout.Place(root, OverviewLayoutKind.LeftToRight, SKRect.Create(400, 400));

        Assert.Equal(points[Named(root, "HUB")].X, points[Named(root, "CAMERA")].X);
        Assert.True(points[Named(root, "KEYBOARD")].X > points[Named(root, "HUB")].X);
    }

    [Fact]
    public void ThePyramidCentresEveryTier()
    {
        var root = Overview();
        var points = OverviewLayout.Place(root, OverviewLayoutKind.Pyramid, SKRect.Create(400, 400));

        foreach (var tier in root.All().GroupBy(node => node.Tier))
        {
            Assert.Equal(200, tier.Average(node => points[node].X), 3);
        }
    }

    [Fact]
    public void CirclesPutTheComputerInTheMiddleAndEachBoxInsideItsTiersBand()
    {
        var root = Overview(tierLimit: 6);
        var area = SKRect.Create(400, 400);
        var points = OverviewLayout.Place(root, OverviewLayoutKind.Circles, area);

        Assert.Equal(new SKPoint(200, 200), points[root]);
        foreach (var node in root.All())
        {
            var distance = SKPoint.Distance(points[node], new SKPoint(200, 200));
            Assert.Equal(OverviewLayout.Ring(area, node.Tier, root.DeepestTier), distance, 2);
            Assert.InRange(distance, node.Tier == 1 ? 0 : OverviewLayout.RingEdge(area, node.Tier - 1, root.DeepestTier) + 11,
                OverviewLayout.RingEdge(area, node.Tier, root.DeepestTier) - 11);
        }
    }

    [Theory]
    [InlineData(OverviewLayoutKind.Circles)]
    [InlineData(OverviewLayoutKind.LeftToRight)]
    [InlineData(OverviewLayoutKind.TopToBottom)]
    [InlineData(OverviewLayoutKind.Pyramid)]
    public void EveryLayoutDraws(OverviewLayoutKind kind)
    {
        var png = OverviewDrawing.Png(Overview(tierLimit: 6), kind, 600, 400, 1);

        using var bitmap = SKBitmap.Decode(png);
        Assert.Equal((600, 400), (bitmap.Width, bitmap.Height));
    }

    // A box lies along its ring, so its outer corners are its farthest point from the middle: they stay inside the band.
    [Theory]
    [InlineData(400, 400)]
    [InlineData(500, 350)]
    [InlineData(1000, 640)]
    public void CirclesBoxesStayInsideTheirBand(float width, float height)
    {
        var root = Overview(tierLimit: 6);
        var area = SKRect.Create(width, height);
        foreach (var node in root.All().Where(node => node.Kind != OverviewNodeKind.Computer))
        {
            var box = OverviewDrawing.BoxWidth(node, OverviewLayoutKind.Circles, area, root.DeepestTier, 168);
            var ring = OverviewLayout.Ring(area, node.Tier, root.DeepestTier);
            var corner = MathF.Sqrt(((ring + 11) * (ring + 11)) + (box * box / 4));
            Assert.True(corner <= OverviewLayout.RingEdge(area, node.Tier, root.DeepestTier), $"{node.Name}: {corner}");
        }
    }

    // #713: a small tree is drawn larger, so it fills the window instead of sitting small in it; a large one is not
    // shrunk below its own size.
    [Theory]
    [InlineData(UsbHelper.App.Overview.OverviewLayoutKind.Circles)]
    [InlineData(UsbHelper.App.Overview.OverviewLayoutKind.LeftToRight)]
    [InlineData(UsbHelper.App.Overview.OverviewLayoutKind.TopToBottom)]
    [InlineData(UsbHelper.App.Overview.OverviewLayoutKind.Pyramid)]
    public void ASmallTreeIsDrawnLargerToFillTheWindow(UsbHelper.App.Overview.OverviewLayoutKind kind)
    {
        var small = Overview();

        Assert.True(OverviewDrawing.Zoom(small, kind, new SKSize(976, 600)) > 1.3f);
        Assert.Equal(1, OverviewDrawing.Zoom(small, kind, new SKSize(200, 150)));
        Assert.True(OverviewDrawing.Zoom(small, kind, new SKSize(5000, 5000)) <= OverviewDrawing.MaxZoom);
    }
}
