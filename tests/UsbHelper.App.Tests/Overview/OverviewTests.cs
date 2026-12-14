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
    private static OverviewNode Overview(int? tierLimit = null, bool measured = true)
    {
        var root = Hub("ROOT", Hub("HUB", Device("KEYBOARD"), null), Device("CAMERA"));
        var viewModel = new MainViewModel(null, [], new ComputerIdentity("Apple Inc.", "MacBookPro18,2"), () => [], new EventLog());
        viewModel.IncludeThisComputer = measured; // Off at every start.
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

    // The tree row and the overview box say the same tier for every hub and device, whether or not this computer is
    // measured, and with or without a Mac's hidden hub: one count everywhere.
    [Theory]
    [InlineData(null, true)]
    [InlineData(6, true)]
    [InlineData(6, false)]
    [InlineData(7, true)]
    public void TheTreeAndTheOverviewSayTheSameTier(int? tierLimit, bool measured)
    {
        var root = Hub("ROOT", Hub("HUB", Device("KEYBOARD"), null), Device("CAMERA"));
        var viewModel = new MainViewModel(null, [], new ComputerIdentity("Apple Inc.", "MacBookPro18,2"), () => [], new EventLog());
        viewModel.IncludeThisComputer = measured;
        viewModel.Load([new UsbNode("C1", UsbNodeKind.Controller, "Controller", [root]) { TierLimit = tierLimit }]);

        var overview = viewModel.Overview();

        foreach (var name in new[] { "HUB", "KEYBOARD", "CAMERA" })
        {
            var row = Rows(viewModel.Roots[0]).Single(item => item.Id == name);
            Assert.Equal(row.Tier, Named(overview, name).Tier);
            Assert.EndsWith($"Tier {row.Tier}", row.TierText!.Split(',')[0]);
        }
    }

    private static IEnumerable<NodeViewModel> Rows(NodeViewModel item) =>
        item.WrittenChildren.SelectMany(child => new[] { child.Item }.Concat(Rows(child.Item)));

    // This computer not measured: no built-in hub is drawn or counted, on any platform.
    [Fact]
    public void ABuiltInHubIsLeftOutWhenThisComputerIsNotMeasured()
    {
        var root = Overview(tierLimit: 6, measured: false);

        Assert.DoesNotContain(root.All(), node => node.Kind == OverviewNodeKind.BuiltInHub);
        Assert.Equal(2, Named(root, "HUB").Tier);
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
        viewModel.IncludeThisComputer = true; // Off at every start.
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

    // Owner 2026-12-11: top to bottom, every box as wide as its name needs, packed so no two boxes of a tier overlap,
    // a short branch beside a deeper one instead of in a column of its own.
    [Fact]
    public void PackedBoxesNeverOverlapOnATier()
    {
        static OverviewNode Box(string name, int tier, params OverviewNode[] children) =>
            new(name, tier, children.Length > 0 ? OverviewNodeKind.Hub : OverviewNodeKind.Device, StatusLabel.WithinLimits, children);
        var root = new OverviewNode("Host", 1, OverviewNodeKind.Computer, null,
        [
            Box("Hub", 2, Box("Hub", 3, Box("USB 10/100/1000 LAN", 4)), Box("Receiver", 3), Box("Hub", 3, Box("Poly Voyager Focus 2 Series", 4))),
            Box("Fingerprint", 2), Box("Integrated Camera", 2),
        ]);
        float Width(OverviewNode node) => (node.Name.Length * 6) + 8;

        var centres = OverviewLayout.Packed(root, Width, out var total);

        foreach (var tier in root.All().GroupBy(node => node.Tier))
        {
            var row = tier.OrderBy(node => centres[node]).ToList();
            foreach (var (a, b) in row.Zip(row.Skip(1)))
            {
                Assert.True(centres[b] - centres[a] >= (Width(a) + Width(b)) / 2 - 0.01f, $"{a.Name} and {b.Name} overlap");
            }
        }
        Assert.All(root.All(), node => Assert.InRange(centres[node], (Width(node) / 2) - 0.01f, total - (Width(node) / 2) + 0.01f));
        // Narrower than every leaf side by side: the tier-2 devices sit beside the hub's branch, not past its widest leaf.
        Assert.True(total < root.All().Where(node => node.Children.Count == 0).Sum(Width));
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
    public void CirclesPutTheComputerInTheMiddleAndEachBoxInsideItsTiersBand()
    {
        var root = Overview(tierLimit: 6);
        var area = SKRect.Create(400, 400);
        var points = OverviewLayout.Place(root, OverviewLayoutKind.Circles, area);

        Assert.Equal(new SKPoint(200, 200), points[root]);
        foreach (var node in root.All())
        {
            var distance = SKPoint.Distance(points[node], new SKPoint(200, 200));
            Assert.Equal(OverviewLayout.Ring(area, node.Tier, OverviewNode.ShownTiers), distance, 2);
            Assert.InRange(distance, node.Tier == 1 ? 0 : OverviewLayout.RingEdge(area, node.Tier - 1, OverviewNode.ShownTiers) + 11,
                OverviewLayout.RingEdge(area, node.Tier, OverviewNode.ShownTiers) - 11);
        }
    }

    [Theory]
    [InlineData(OverviewLayoutKind.Circles)]
    [InlineData(OverviewLayoutKind.LeftToRight)]
    [InlineData(OverviewLayoutKind.TopToBottom)]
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
            var box = OverviewDrawing.BoxWidth(node, OverviewLayoutKind.Circles, area, OverviewNode.ShownTiers, 168);
            var ring = OverviewLayout.Ring(area, node.Tier, OverviewNode.ShownTiers);
            var corner = MathF.Sqrt(((ring + 11) * (ring + 11)) + (box * box / 4));
            Assert.True(corner <= OverviewLayout.RingEdge(area, node.Tier, OverviewNode.ShownTiers), $"{node.Name}: {corner}");
        }
    }

    // #713: a small tree is drawn larger, so it fills the window instead of sitting small in it; a large one is not
    // shrunk below its own size.
    [Theory]
    [InlineData(OverviewLayoutKind.Circles)]
    [InlineData(OverviewLayoutKind.LeftToRight)]
    [InlineData(OverviewLayoutKind.TopToBottom)]
    public void ATreeIsDrawnLargerToFillTheWindowButNotPastMaxZoom(OverviewLayoutKind kind)
    {
        var small = Overview();

        Assert.True(OverviewDrawing.Zoom(small, kind, new SKSize(1400, 900)) > 1.2f);
        Assert.Equal(1, OverviewDrawing.Zoom(small, kind, new SKSize(200, 150)));
        Assert.True(OverviewDrawing.Zoom(small, kind, new SKSize(5000, 5000)) <= OverviewDrawing.MaxZoom);
    }

    // A chain of boxes, the computer on tier 1 and one box a tier down to the deepest.
    private static OverviewNode Chain(int deepest, long? maxTier = null)
    {
        OverviewNode? below = null;
        for (var tier = deepest; tier >= 2; tier--)
        {
            below = new OverviewNode($"Box {tier}", tier, OverviewNodeKind.Hub, StatusLabel.WithinLimits, below == null ? [] : [below]);
        }
        return new OverviewNode("Host", 1, OverviewNodeKind.Computer, null, below == null ? [] : [below]) { MaxTier = maxTier };
    }

    // The overview always shows seven tiers: a tree of two tiers, one of seven and one of ten are drawn at the same scale,
    // whatever the layout.
    [Theory]
    [InlineData(OverviewLayoutKind.Circles)]
    [InlineData(OverviewLayoutKind.LeftToRight)]
    [InlineData(OverviewLayoutKind.TopToBottom)]
    public void EveryTreeIsDrawnAtOneScale(OverviewLayoutKind kind)
    {
        var size = new SKSize(976, 600);
        var zoom = OverviewDrawing.Zoom(Overview(), kind, size);

        Assert.Equal(zoom, OverviewDrawing.Zoom(Chain(7), kind, size));
        Assert.Equal(zoom, OverviewDrawing.Zoom(Chain(10), kind, size));
        // The computer sits in the same place whatever the depth.
        var area = SKRect.Create(size.Width, size.Height);
        Assert.Equal(OverviewLayout.Place(Overview(), kind, area).Single(pair => pair.Key.Tier == 1).Value,
            OverviewLayout.Place(Chain(10), kind, area).Single(pair => pair.Key.Tier == 1).Value);
    }

    // Past tier 6 every box goes in the last band, "Tier 7+", the death zone: a row each, in order, spread across it.
    [Fact]
    public void BoxesPastTierSixGoInTheDeathZone()
    {
        var root = Chain(10);
        var area = SKRect.Create(400, 700); // Seven bands of 100.
        var rows = OverviewLayout.Place(root, OverviewLayoutKind.TopToBottom, area).OrderBy(pair => pair.Key.Tier).Select(pair => pair.Value.Y).ToList();

        Assert.Equal(new float[] { 50, 150, 250, 350, 450, 550 }, rows.Take(6).Select(y => MathF.Round(y)));
        Assert.All(rows.Skip(6), y => Assert.InRange(y, 610, 690));
        Assert.Equal(rows.Skip(6).Order(), rows.Skip(6));
        Assert.Equal(7, OverviewLayout.Along(7, 7)); // Tier 7 alone: the middle of its band.
        Assert.Equal(("Tier 6", "Tier 7+", "Tier 7+"), (OverviewDrawing.TierName(6), OverviewDrawing.TierName(7), OverviewDrawing.TierName(10)));

        var circles = SKRect.Create(600, 600);
        foreach (var point in OverviewLayout.Place(root, OverviewLayoutKind.Circles, circles).Where(pair => pair.Key.Tier >= 7).Select(pair => pair.Value))
        {
            Assert.InRange(SKPoint.Distance(point, new SKPoint(300, 300)), OverviewLayout.RingEdge(circles, 6, 7), OverviewLayout.RingEdge(circles, 7, 7));
        }
    }

    // The death zone is red with no philosophy selected: past tier 7 is past what USB allows.
    [Fact]
    public void TheDeathZoneIsRed()
    {
        using var bitmap = SKBitmap.Decode(OverviewDrawing.Png(Chain(9), OverviewLayoutKind.TopToBottom, 600, 400, 1));
        var zone = bitmap.GetPixel(6, (int)(4 + (6.5f * 56)));

        Assert.True(zone.Red > zone.Green + 20, zone.ToString());
        Assert.Equal(SKColors.White, bitmap.GetPixel(6, (int)(4 + (5.5f * 56)))); // Tier 6, as before.
    }

    // A philosophy with a maximum tier, such as audio's max tier 4: that tier is orange, every tier past it red, the
    // others as before.
    [Fact]
    public void TheMaxTierIsOrangeAndEveryTierPastItRed()
    {
        Assert.Equal(OverviewDrawing.AtMaxFill, OverviewDrawing.BandColor(4, 4, SKColors.White));
        Assert.Equal(OverviewDrawing.OverMaxFill, OverviewDrawing.BandColor(5, 4, SKColors.White));
        Assert.Equal(OverviewDrawing.OverMaxFill, OverviewDrawing.BandColor(7, 4, SKColors.White));
        Assert.Equal(SKColors.White, OverviewDrawing.BandColor(3, 4, SKColors.White));
        Assert.Equal(SKColors.White, OverviewDrawing.BandColor(5, null, SKColors.White));

        // Drawn top to bottom in 600 by 400: seven bands of 56 points from 4 down, read beside the tier names.
        using var bitmap = SKBitmap.Decode(OverviewDrawing.Png(Chain(3, maxTier: 4), OverviewLayoutKind.TopToBottom, 600, 400, 1));
        SKColor Band(int tier) => bitmap.GetPixel(6, (int)(4 + ((tier - 0.5f) * 56)));
        Assert.Equal(SKColors.White, Band(2));
        Assert.Equal(OverviewDrawing.AtMaxFill, Band(4));
        Assert.Equal(OverviewDrawing.OverMaxFill, Band(5));
        Assert.Equal(OverviewDrawing.OverMaxFill, Band(6)); // Red even where no box reaches.
        Assert.Equal(OverviewDrawing.OverMaxFill, Band(7));
    }

    private static byte[] Render(OverviewNode root, OverviewPalette? palette)
    {
        using var bitmap = new SKBitmap(600, 400);
        using (var canvas = new SKCanvas(bitmap))
        {
            OverviewDrawing.Draw(canvas, root, OverviewLayoutKind.TopToBottom, SKRect.Create(600, 400), colours: palette);
        }
        return bitmap.Bytes;
    }

    private static OverviewNode Computer(params OverviewNode[] children) => new("Host", 1, OverviewNodeKind.Computer, null, children);

    private static OverviewNode Camera(UsbDeviceKind? media, params string[] warnings) =>
        new("Camera", 2, OverviewNodeKind.Device, null, [])
        {
            Media = media,
            Warnings = warnings,
        };

    // #755: the audio, camera or multimedia icon and the warning mark are drawn on the box, and only there.
    [Theory]
    [InlineData(UsbDeviceKind.Camera)]
    [InlineData(UsbDeviceKind.Audio)]
    [InlineData(UsbDeviceKind.CameraAndAudio)]
    public void AMediaDeviceAndAWarningAreDrawn(UsbDeviceKind media)
    {
        var plain = Render(Computer(Camera(null)), null);

        Assert.NotEqual(plain, Render(Computer(Camera(media)), null));
        Assert.NotEqual(plain, Render(Computer(Camera(null, "Reached the limit")), null));
        Assert.NotEqual(Render(Computer(Camera(media)), null), Render(Computer(Camera(media, "Reached the limit")), null));
    }

    // #755: the window draws in the theme's colours: a dark theme gives a dark overview, the PDF's stays on white.
    [Fact]
    public void ADarkThemeGivesADarkOverview()
    {
        var dark = OverviewPalette.FromTheme(new SKColor(0x1E, 0x1E, 0x1E), new SKColor(0xF5, 0xF5, 0xF7), new SKColor(0x0A, 0x84, 0xFF));
        using var bitmap = SKBitmap.Decode(OverviewDrawing.Png(Chain(3), OverviewLayoutKind.TopToBottom, 600, 400, 1));
        using var themed = new SKBitmap(600, 400);
        using (var canvas = new SKCanvas(themed))
        {
            OverviewDrawing.Draw(canvas, Chain(3), OverviewLayoutKind.TopToBottom, SKRect.Create(600, 400), colours: dark);
        }

        Assert.Equal(SKColors.White, bitmap.GetPixel(6, 4 + (int)(5.5f * 56)));
        Assert.Equal(new SKColor(0x1E, 0x1E, 0x1E), themed.GetPixel(6, 4 + (int)(5.5f * 56)));
        Assert.True(OverviewPalette.FromTheme(SKColors.White, SKColors.Black, SKColors.Blue).Shadow < dark.Shadow);
    }
}
