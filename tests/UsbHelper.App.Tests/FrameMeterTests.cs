using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Rendering;

namespace UsbHelper.App.Tests;

/// <summary>The hidden frame-time overlay (#1209): off until asked for, and gone again without a trace.</summary>
[Collection("Headless")]
public class FrameMeterTests
{
    [Fact]
    public async Task TheOverlayShowsTheFrameRateAndTheWorstFrameAndGoesAwayAgain()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(() =>
        {
            var window = new MainWindow { Width = 1100, Height = 700 };
            window.Show();
            var host = window.FindControl<Panel>("DesignSwitch")!;
            var before = host.Children.Count;
            Assert.False(window.Frames.Shown);

            window.Frames.Toggle();
            Assert.Equal(before + 1, host.Children.Count);
            Assert.Equal(RendererDebugOverlays.LayoutTimeGraph | RendererDebugOverlays.RenderTimeGraph, window.RendererDiagnostics.DebugOverlays);

            // 30 frames 10 ms apart, then one that took 100 ms, shown once a quarter second has passed.
            var at = TimeSpan.FromSeconds(1);
            for (var i = 0; i < 30; i++, at += TimeSpan.FromMilliseconds(10))
            {
                window.Frames.Frame(at);
            }
            window.Frames.Frame(at += TimeSpan.FromMilliseconds(250));
            Assert.Contains("worst frame 260 ms", window.Frames.Text, StringComparison.Ordinal);
            Assert.Contains("fps", window.Frames.Text, StringComparison.Ordinal);

            window.Frames.Toggle();
            Assert.Equal(before, host.Children.Count);
            Assert.Equal(RendererDebugOverlays.None, window.RendererDiagnostics.DebugOverlays);
            window.Close();
        }, CancellationToken.None);
    }
}
