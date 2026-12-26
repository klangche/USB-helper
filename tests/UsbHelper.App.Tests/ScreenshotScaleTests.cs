using Avalonia;
using Avalonia.Headless;
using Avalonia.Threading;
using SkiaSharp;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.Database;
using UsbHelper.Core.Detection;
using UsbHelper.Core.Diagnostics;
using UsbHelper.Core.Topology;

namespace UsbHelper.App.Tests;

/// <summary>The screenshot (also the PDF's and the export's) looks the same at any scale, only sharper: on a 200% screen the tree was drawn twice as large.</summary>
[Collection("Headless")]
public class ScreenshotScaleTests
{
    private static UsbNode Port(string id, int number, UsbNode child) =>
        new(id, UsbNodeKind.Port, $"Port {number}", [child]) { PortNumber = number, Bus = UsbBus.Usb3, UserConnectable = true };

    [Fact]
    public async Task TheWindowAtTwiceTheScaleIsTheSamePictureAsAtOnce()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(() =>
        {
            var database = DatabaseFormats.Read(4, EmbeddedDatabase.Files()[4]);
            var viewModel = new MainViewModel(database, [], new ComputerIdentity("Maker", "Model", Platform: "windows-intel"), () => [], new EventLog());
            viewModel.Load([new("C1", UsbNodeKind.Controller, "Controller", [new UsbNode("ROOT", UsbNodeKind.Hub, "Root",
                [Port("R1", 1, new UsbNode("DOCK", UsbNodeKind.Hub, "Dock", [Port("D1", 1, new UsbNode("CAMERA", UsbNodeKind.Device, "CAMERA", []))]))])])]);
            var window = new MainWindow { DataContext = viewModel, Width = 1280, Height = 720 };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            using var one = SKBitmap.Decode(window.TakeScreenshot(1));
            using var two = SKBitmap.Decode(window.TakeScreenshot(2));
            Assert.Equal(one.Width * 2, two.Width);
            using var smaller = two.Resize(new SKImageInfo(one.Width, one.Height), SKSamplingOptions.Default);
            long difference = 0;
            for (var y = 0; y < one.Height; y++)
            {
                for (var x = 0; x < one.Width; x++)
                {
                    var a = one.GetPixel(x, y);
                    var b = smaller.GetPixel(x, y);
                    difference += Math.Abs(a.Red - b.Red) + Math.Abs(a.Green - b.Green) + Math.Abs(a.Blue - b.Blue);
                }
            }
            // Only the edges of the text differ (the average is about 1 of 765); a tree twice as large differs far more.
            Assert.True(difference / (double)(one.Width * one.Height) < 5, $"The average difference per pixel is {difference / (double)(one.Width * one.Height):F1}.");
            window.Close(); // or it keeps listening to dialogs opened by later tests, on another thread
        }, default);
    }

    [Fact]
    public async Task ALaidOutPictureAtTwiceTheScaleKeepsTheShadowsAndTheSize()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(() =>
        {
            var database = DatabaseFormats.Read(4, EmbeddedDatabase.Files()[4]);
            var viewModel = new MainViewModel(database, [], new ComputerIdentity("Maker", "Model", Platform: "windows-intel"), () => [], new EventLog());
            viewModel.Load([new("C1", UsbNodeKind.Controller, "Controller", [new UsbNode("ROOT", UsbNodeKind.Hub, "Root",
                [Port("R1", 1, new UsbNode("DOCK", UsbNodeKind.Hub, "Dock", [Port("D1", 1, new UsbNode("CAMERA", UsbNodeKind.Device, "CAMERA", []))]))])])]);
            var layout = new Size(1280, 720);
            var window = new MainWindow { DataContext = viewModel, Width = 1280, Height = 720 };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            using var one = SKBitmap.Decode(window.TakeScreenshot(1, layout));
            using var two = SKBitmap.Decode(window.TakeScreenshot(2, layout));
            Assert.Equal((2560, 1440), (two.Width, two.Height));
            using var smaller = two.Resize(new SKImageInfo(one.Width, one.Height), SKSamplingOptions.Default);
            // Shadows (the page card, the tab) are part of the 1x picture; without them at 2x the pictures differ at every edge.
            var difference = Difference(one, smaller);
            Assert.True(difference < 5, $"The average difference per pixel is {difference:F1}.");
            // The page card casts a shadow: just under its bottom edge (about y 658 of 720) the picture is darker than the page further down.
            Assert.True(HasShadowUnderTheCard(one, 1), "No shadow under the page card at 1x.");
            Assert.True(HasShadowUnderTheCard(two, 2), "No shadow under the page card at 2x.");
            window.Close();
        }, default);
    }

    // The same test the CI runs on every published picture (release/check-shadow.py).
    private static bool HasShadowUnderTheCard(SKBitmap picture, int scale)
    {
        var x = picture.Width / 2;
        var page = picture.GetPixel(x, 668 * scale);
        var darkest = Enumerable.Range(660 * scale, 6 * scale).Min(y => picture.GetPixel(x, y).Red + picture.GetPixel(x, y).Green + picture.GetPixel(x, y).Blue);
        return darkest + 12 < page.Red + page.Green + page.Blue;
    }

    private static double Difference(SKBitmap a, SKBitmap b)
    {
        long difference = 0;
        for (var y = 0; y < a.Height; y++)
        {
            for (var x = 0; x < a.Width; x++)
            {
                var p = a.GetPixel(x, y);
                var q = b.GetPixel(x, y);
                difference += Math.Abs(p.Red - q.Red) + Math.Abs(p.Green - q.Green) + Math.Abs(p.Blue - q.Blue);
            }
        }
        return difference / (double)(a.Width * a.Height);
    }

    [Fact]
    public async Task ASmallWindowGivesTheSamePictureAsALargeOne()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(() =>
        {
            var database = DatabaseFormats.Read(4, EmbeddedDatabase.Files()[4]);
            var viewModel = new MainViewModel(database, [], new ComputerIdentity("Maker", "Model", Platform: "windows-intel"), () => [], new EventLog());
            viewModel.Load([new("C1", UsbNodeKind.Controller, "Controller", [new UsbNode("ROOT", UsbNodeKind.Hub, "Root",
                [Port("R1", 1, new UsbNode("DOCK", UsbNodeKind.Hub, "Dock", [Port("D1", 1, new UsbNode("CAMERA", UsbNodeKind.Device, "CAMERA", []))]))])])]);
            var layout = new Size(1280, 720);
            var large = new MainWindow { DataContext = viewModel, Width = 1280, Height = 720 };
            large.Show();
            Dispatcher.UIThread.RunJobs();
            large.UpdateLayout();
            using var reference = SKBitmap.Decode(large.TakeScreenshot(2, layout));
            large.Close();

            var small = new MainWindow { DataContext = viewModel, Width = 1028, Height = 600 };
            small.Show();
            Dispatcher.UIThread.RunJobs();
            small.UpdateLayout();
            var contentBefore = ((Avalonia.Controls.Control)small.Content!).Bounds;
            using var picture = SKBitmap.Decode(small.TakeScreenshot(2, layout));
            Assert.Equal((2560, 1440), (picture.Width, picture.Height));
            Assert.Equal((2560, 1440), (reference.Width, reference.Height));
            var difference = Difference(reference, picture);
            Assert.True(difference < 1, $"The average difference per pixel is {difference:F2}.");

            // The window itself is laid out again as it was.
            Dispatcher.UIThread.RunJobs();
            small.UpdateLayout();
            Assert.Equal(contentBefore, ((Avalonia.Controls.Control)small.Content!).Bounds);
            small.Close();
        }, default);
    }

    /// <summary>Every shadow of the V2 design (V2Lift, V2CardShadow) must fall where nothing clips it: the page card, the rail, the selected tab, the header buttons.</summary>
    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task NothingCutsOffAShadow(string theme)
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(() =>
        {
            var database = DatabaseFormats.Read(4, EmbeddedDatabase.Files()[4]);
            var viewModel = new MainViewModel(database, [], new ComputerIdentity("Maker", "Model", Platform: "windows-intel"), () => [], new EventLog());
            viewModel.Load([new("C1", UsbNodeKind.Controller, "Controller", [new UsbNode("ROOT", UsbNodeKind.Hub, "Root",
                [Port("R1", 1, new UsbNode("DOCK", UsbNodeKind.Hub, "Dock", [Port("D1", 1, new UsbNode("CAMERA", UsbNodeKind.Device, "CAMERA", []))]))])])]);
            var window = new MainWindow { DataContext = viewModel, Width = 1280, Height = 720, RequestedThemeVariant = theme == "Dark" ? Avalonia.Styling.ThemeVariant.Dark : Avalonia.Styling.ThemeVariant.Light };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var cut = new List<string>();
            var casters = 0;
            foreach (var visual in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window))
            {
                var shadows = visual is Avalonia.Controls.Border border ? border.BoxShadow : visual is Avalonia.Controls.Presenters.ContentPresenter presenter ? presenter.BoxShadow : default;
                if (shadows.Count == 0)
                {
                    continue;
                }
                casters++;
                var reach = 0.0;
                for (var i = 0; i < shadows.Count; i++)
                {
                    reach = Math.Max(reach, shadows[i].Blur + Math.Max(Math.Abs(shadows[i].OffsetX), Math.Abs(shadows[i].OffsetY)) + shadows[i].Spread);
                }
                var top = visual.TranslatePoint(default, window)!.Value;
                var extent = new Rect(top, visual.Bounds.Size).Inflate(reach);
                foreach (var ancestor in Avalonia.VisualTree.VisualExtensions.GetVisualAncestors(visual))
                {
                    // The window and the design's own root are the picture's edge; nothing is drawn beyond them anyway.
                    if (ancestor is Avalonia.Controls.Window or DesignShell || !ancestor.ClipToBounds)
                    {
                        continue;
                    }
                    var box = new Rect(ancestor.TranslatePoint(default, window)!.Value, ancestor.Bounds.Size);
                    if (!box.Contains(extent))
                    {
                        cut.Add($"{visual.GetType().Name} {(visual as Avalonia.Controls.Control)?.Name} is cut by {ancestor.GetType().Name}");
                    }
                }
            }
            Assert.True(casters >= 6, $"Only {casters} shadows found.");
            Assert.True(cut.Count == 0, string.Join("; ", cut));
            window.Close();
        }, default);
    }

    [Theory]
    [InlineData("example-mac.json", "MacBook Pro (16-inch, 2021)")]
    [InlineData("example-asus.json", "ASUS")]
    public async Task TheExampleSetupLooksLikeTheAppRunningOnThatComputer(string name, string computer)
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(() =>
        {
            var database = DatabaseFormats.Read(4, EmbeddedDatabase.Files()[4]);
            var log = new EventLog();
            var viewModel = new MainViewModel(database, [], new ComputerIdentity("Maker", "Model", Platform: "linux-intel"), () => [], log);
            // The machine that runs the app has a device of its own, which the example must leave no trace of (it showed as "missing").
            viewModel.Load([new UsbNode("C", UsbNodeKind.Controller, "Controller", [new UsbNode("H", UsbNodeKind.Hub, "Root hub", [new UsbNode("P", UsbNodeKind.Port, "Port 1", [new UsbNode("D", UsbNodeKind.Device, "Runner stick", [])]) { PortNumber = 1 }])])], []);
            using (var example = typeof(MainWindow).Assembly.GetManifestResourceStream(name)!)
            using (var reader = new StreamReader(example))
            {
                viewModel.ShowExample(reader.ReadToEnd());
            }
            Assert.False(viewModel.HasDisconnected);
            // The runner's own system is not ticked: the same systems are judged whatever machine takes the picture.
            Assert.DoesNotContain(viewModel.OperatingSystems, option => option.IsChecked && option.Profile.Id.StartsWith("linux-", StringComparison.Ordinal));
            Assert.DoesNotContain("linux-", log.Export());
            Assert.DoesNotContain("Runner stick", log.Export());
            Assert.False(viewModel.IsViewing);
            Assert.Null(viewModel.ViewingText);
            Assert.Contains(computer, viewModel.DetectedComputer + "|" + viewModel.HostName);
            Assert.Contains("Poly BT700", TreeText.Render(viewModel.Roots[0]));
            Assert.Contains("Shure ANIUSB-MATRIX", TreeText.Render(viewModel.Roots[0]));
            // The Shure sits on the dock's USB 2.0 hub, next to the webcam, not behind a second hub.
            var rows = TreeText.Render(viewModel.Roots[0]).Split('\n');
            Assert.Equal(rows.Single(row => row.Contains("Insta360")).IndexOf("Insta360", StringComparison.Ordinal), rows.Single(row => row.Contains("Shure")).IndexOf("Shure", StringComparison.Ordinal));
            var window = new MainWindow { DataContext = viewModel, Width = 1280, Height = 720 };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var png = window.TakeScreenshot(2, new Size(1280, 720));
            using var picture = SKBitmap.Decode(png);
            Assert.Equal((2560, 1440), (picture.Width, picture.Height));
            window.Close();
        }, default);
    }

    // The limit lines run unbroken from the ruler down the tree: every row between the first and the last USB row has the same lines,
    // the USB4 dock row included (its lines were missing). The PDF draws each row's own lines, so it had the same gap.
    [Theory]
    [InlineData("example-mac.json")]
    [InlineData("example-asus.json")]
    public async Task EveryRowOfTheTreeCarriesTheSameLimitLines(string name)
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(() =>
        {
            var database = DatabaseFormats.Read(4, EmbeddedDatabase.Files()[4]);
            var viewModel = new MainViewModel(database, [], new ComputerIdentity("Maker", "Model"), () => [], new EventLog());
            using (var example = typeof(MainWindow).Assembly.GetManifestResourceStream(name)!)
            using (var reader = new StreamReader(example))
            {
                viewModel.ShowExample(reader.ReadToEnd());
            }
            static IEnumerable<NodeViewModel> Rows(NodeViewModel node) => node.Rows.Where(row => row.Id != NodeViewModel.DisplaysId).SelectMany(row => new[] { row }.Concat(Rows(row)));
            var rows = Rows(viewModel.Roots[0]).ToList();
            Assert.Contains(rows, row => row.Text?.StartsWith("USB4 dock", StringComparison.Ordinal) == true);
            var lines = rows[0].BarLines;
            Assert.NotEmpty(lines);
            foreach (var row in rows)
            {
                Assert.True(lines.SequenceEqual(row.BarLines), $"{row.Text}: the limit lines differ from the first row's");
            }
        }, default);
    }
}
