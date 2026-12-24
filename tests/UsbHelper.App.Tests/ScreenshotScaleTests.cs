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
}
