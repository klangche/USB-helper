using Avalonia.Controls;
using Avalonia.Headless;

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

            // A hang while the display is hidden is in the graph the moment it is shown again, after what was there before.
            var before5 = window.Frames.Graphed.ToList();
            window.Frames.Frame(at += TimeSpan.FromSeconds(3));
            for (var i = 0; i < 20; i++)
            {
                window.Frames.Frame(at += TimeSpan.FromMilliseconds(100));
            }
            window.Frames.Toggle();
            window.UpdateLayout();
            var shown = window.Frames.Graphed.ToList();
            Assert.Equal(300, shown.Count);
            Assert.Contains(3000, shown);
            Assert.Contains(5100, shown);
            Assert.NotEqual(before5, shown);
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
