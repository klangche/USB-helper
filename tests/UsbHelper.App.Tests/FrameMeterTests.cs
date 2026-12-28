using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Rendering;
using Avalonia.Threading;

namespace UsbHelper.App.Tests;

/// <summary>The hidden frame-time overlay (#1209): off until asked for, and gone again without a trace.</summary>
[Collection("Headless")]
public class FrameMeterTests
{
    // The real graphs: hidden they draw nothing and go on collecting, and shown again they are as full as before and more.
    [Fact]
    public async Task HidingTheGraphsNeverEmptiesThem()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(() =>
        {
            var window = new MainWindow { Width = 1100, Height = 700 };
            window.Show();
            void Draw()
            {
                for (var i = 0; i < 5; i++)
                {
                    window.InvalidateVisual();
                    Dispatcher.UIThread.RunJobs();
                    window.CaptureRenderedFrame()?.Dispose();
                }
            }
            List<(int Frames, double Width)> Read() => [.. OverlayGraphs.Graphs(window).Select(graph => (
                (int)OverlayGraphs.Field(graph, "_frameCount").GetValue(graph)!,
                ((Avalonia.Size)OverlayGraphs.Field(graph, "_size").GetValue(graph)!).Width))];

            window.Frames.Toggle();
            Draw();
            var shown = Read();
            Assert.Equal(4, shown.Count);
            Assert.All(shown, graph => Assert.Equal(360, graph.Width));
            Assert.True(shown[1].Frames > 0, "The render graph has frames.");

            window.Frames.Toggle();
            Draw();
            var hidden = Read();
            Assert.All(hidden, graph => Assert.Equal(0, graph.Width));
            Assert.True(hidden[1].Frames > shown[1].Frames, "Hidden, it goes on collecting.");

            window.Frames.Toggle();
            var again = Read();
            Assert.All(again, graph => Assert.Equal(360, graph.Width));
            Assert.Equal(hidden.Select(graph => graph.Frames), again.Select(graph => graph.Frames));

            // Clear log and Refresh delete what was measured: a shown display starts over, with empty graphs.
            window.Frames.Clear();
            Assert.True(window.Frames.Measuring);
            Assert.False(window.Frames.HasData);
            Assert.All(Read(), graph => Assert.Equal(0, graph.Frames));
            window.Frames.Toggle();
            window.Frames.Clear();
            Assert.False(window.Frames.Measuring);
            Assert.Null(window.Frames.Countdown);
            window.Frames.Toggle();

            // A stopped run is over: its graphs are emptied, and the next one starts whole.
            window.Frames.Saved();
            Draw();
            Assert.Equal(RendererDebugOverlays.None, window.RendererDiagnostics.DebugOverlays);
            Assert.All(Read(), graph => Assert.Equal(0, graph.Frames));
            window.Close();
        }, CancellationToken.None);
    }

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

            // On and off as often as asked: it once showed only the first time.
            for (var i = 0; i < 3; i++)
            {
                window.Frames.Toggle();
                Assert.True(window.Frames.Shown);
                window.Frames.Toggle();
                Assert.False(window.Frames.Shown);
            }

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
            Assert.True(window.Frames.HasData is false); // Under a second of frames: nothing to save yet.

            // Two seconds of frames make rows that stay after the overlay is off, and hold no more than five minutes.
            window.Frames.Toggle();
            for (var i = 0; i < 40000; i++, at += TimeSpan.FromMilliseconds(100))
            {
                window.Frames.Frame(at);
            }
            window.Frames.Toggle();
            var lines = window.Frames.Csv().TrimEnd().Split('\n');
            Assert.Equal("time,fps,worst_frame_ms,window", lines[2]);
            Assert.Equal(3600 + 3, lines.Length);
            Assert.EndsWith(",10,100," + lines[^1].Split(',')[3], lines[^1], StringComparison.Ordinal);

            // Hiding and showing does not start over: the time and the rows go on, and the summary covers the whole run.
            var summary = window.Frames.Summary();
            Assert.Contains("ran 1 h 6 min", summary, StringComparison.Ordinal);
            Assert.StartsWith("# USB-helper", lines[0], StringComparison.Ordinal);
            window.Frames.Toggle();
            Assert.DoesNotContain("Measuring", window.Frames.Text, StringComparison.Ordinal);
            window.Frames.Toggle();
            Assert.Equal(summary, window.Frames.Summary());

            // A long pause in the middle of a second gets its own row.
            window.Frames.Toggle();
            for (var i = 0; i < 5; i++, at += TimeSpan.FromMilliseconds(100))
            {
                window.Frames.Frame(at);
            }
            window.Frames.Frame(at += TimeSpan.FromSeconds(5));
            var last = window.Frames.Csv().TrimEnd().Split('\n')[^2..];
            Assert.Equal("100", last[0].Split(',')[2]);
            Assert.Equal("5100", last[1].Split(',')[2]);
            window.Frames.Toggle();

            // Hidden, it stops after 15 minutes; showing it before that cancels the countdown.
            Assert.Equal(TimeSpan.FromMinutes(15), window.Frames.Countdown);
            window.Frames.Toggle();
            Assert.Null(window.Frames.Countdown);
            window.Frames.Toggle();
            Assert.True(window.Frames.Measuring);
            window.Frames.Expire();
            Assert.False(window.Frames.Measuring);
            Assert.True(window.Frames.HasData);
            Assert.Contains("now stopped", window.Frames.Summary(), StringComparison.Ordinal);

            // Stopped, it can be saved for 5 minutes and is then deleted.
            Assert.Equal(TimeSpan.FromMinutes(5), window.Frames.Countdown);
            window.Frames.Expire();
            Assert.False(window.Frames.HasData);
            Assert.Empty(window.Frames.Summary());

            // Saving the data stops the run and takes the display off; showing it then starts a new one.
            window.Frames.Toggle();
            for (var i = 0; i < 30; i++, at += TimeSpan.FromMilliseconds(100))
            {
                window.Frames.Frame(at);
            }
            window.Frames.Saved();
            Assert.False(window.Frames.Shown);
            Assert.False(window.Frames.Measuring);
            Assert.True(window.Frames.HasData);
            window.Frames.Toggle();
            Assert.False(window.Frames.HasData);
            window.Frames.Toggle();

            // A failure turns it off and leaves the window running.
            window.Frames.Toggle();
            window.Frames.Fail(new InvalidOperationException("test"));
            Assert.False(window.Frames.Shown);
            Assert.Equal(before, host.Children.Count);
            window.Frames.Toggle();
            Assert.True(window.Frames.Shown);
            window.Frames.Toggle();
            window.Close();
        }, CancellationToken.None);
    }
}
