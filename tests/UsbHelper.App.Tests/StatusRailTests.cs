using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace UsbHelper.App.Tests;

/// <summary>The closed status rail is one big button; the open panel closes from its arrow and its right edge, top to bottom.</summary>
[Collection("Headless")]
public class StatusRailTests
{
    [Fact]
    public async Task AClickAnywhereOpensTheRailAndOnlyTheArrowClosesIt()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(async () =>
        {
            var shell = new DesignShell();
            var window = new Window { Content = shell, Width = 900, Height = 700 };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var rail = shell.FindControl<Border>("StatusRail")!;
            var arrow = shell.FindControl<ToggleButton>("RailToggle")!;
            var open = shell.FindControl<DockPanel>("RailOpen")!;

            void Click(Visual target, double x, double y)
            {
                var point = target.TranslatePoint(new Point(x, y), window)!.Value;
                window.MouseDown(point, MouseButton.Left);
                window.MouseUp(point, MouseButton.Left);
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
            }

            Assert.False(open.IsVisible);
            // A screen reader still gets the status, though the words are drawn.
            var status = ControlAutomationPeer.CreatePeerForElement(shell.FindControl<StatusMorph>("Morph")!);
            Assert.True(status.IsControlElement());
            Assert.Equal(AutomationControlType.Text, status.GetAutomationControlType());
            Assert.Null(rail.Cursor); // the normal arrow, not a hand

            // The hint: out a few pixels and back, without taking room from the content.
            var slot = shell.FindControl<Panel>("RailSlot")!;
            rail.Transitions = null;
            shell.Peek();
            Assert.Equal(MotionPolicy.Reduced ? 44 : 56, rail.Width);
            Assert.Equal(64, slot.Width);
            Thread.Sleep(500);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(44, rail.Width);

            Click(rail, rail.Bounds.Width / 2, rail.Bounds.Height - 30); // far below the arrow
            Assert.True(open.IsVisible);

            Click(rail, 20, rail.Bounds.Height - 10); // the open panel itself does not close
            Assert.True(open.IsVisible);

            Click(arrow, arrow.Bounds.Width / 2, arrow.Bounds.Height / 2);
            // The content fades out first. Awaiting lets the dispatcher run its timers, however slow the machine.
            for (var wait = 0; wait < 100 && open.IsVisible; wait++)
            {
                await Task.Delay(50);
            }
            window.UpdateLayout();
            Assert.False(open.IsVisible);

            Click(rail, rail.Bounds.Width / 2, 20); // where the arrow is: opens once, not twice
            Assert.True(open.IsVisible);

            // Open, the whole right edge closes it too, and nothing of the content is under that strip.
            var edge = shell.FindControl<Border>("RailEdge")!;
            Assert.Equal(rail.Bounds.Height - 2, edge.Bounds.Height, 1);
            var strip = edge.TranslatePoint(default, rail)!.Value.X;
            Assert.Equal(rail.Bounds.Width - 1, strip + edge.Bounds.Width, 1);
            Assert.True(open.TranslatePoint(new Point(open.Bounds.Width, 0), rail)!.Value.X <= strip, "the strip covers the content");
            Assert.True(arrow.Focusable);
            foreach (var y in new[] { 20, rail.Bounds.Height / 2, rail.Bounds.Height - 8 })
            {
                Click(rail, rail.Bounds.Width - 4, y);
                Assert.False(arrow.IsChecked); // closed, and not opened again by the same click
                Click(arrow, arrow.Bounds.Width / 2, arrow.Bounds.Height / 2);
                Assert.True(arrow.IsChecked);
            }
            window.Close();
            return true;
        }, CancellationToken.None);
    }

    // Owner 2026-12-26: the word's first letter travels from where it stands to where it ends, both ways.
    [Theory]
    [InlineData(40.0, 20.0)]
    [InlineData(52.0, 17.0)]
    public void TheWordRunsInAPipeThatStandsStillAtTheRightEdge(double barHeight, double lineMiddle)
    {
        // Longer than the longest status word.
        var advances = Enumerable.Repeat(9.5, 20).ToList();
        // Closed: it hangs straight down under the capsule, first letter on top.
        var closed = StatusMorph.Along(advances, 26, lineMiddle, barHeight, 0);
        Assert.Equal(new Point(13, barHeight + 10), closed[0].At, (a, b) => Point.Distance(a, b) < 0.001);
        Assert.All(closed, place => Assert.Equal(Math.PI / 2, place.Angle, 6));
        // Open: it lies level from the start of the bar.
        var open = StatusMorph.Along(advances, 422, lineMiddle, barHeight, 1);
        Assert.Equal(18, open[0].At.X, 6);
        Assert.All(open, place => Assert.Equal(0, place.Angle, 6));

        for (var width = 26.0; width <= 422; width += 4)
        {
            for (var step = 0; step <= 50; step++)
            {
                foreach (var (at, _) in StatusMorph.Along(advances, width, lineMiddle, barHeight, step / 50.0))
                {
                    // Inside the panel, and on the path: never right of the pipe's standing part, and on it below the corner.
                    Assert.InRange(at.X, 0, width - 13 + 0.001);
                    Assert.True(at.Y <= lineMiddle + 26 + 0.001 || Math.Abs(at.X - (width - 13)) < 0.001, $"off the pipe at {width}, {step}");
                }
            }
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheWordStopsNoLaterThanThePanel(bool opening)
    {
        var advances = Enumerable.Repeat(8.5, 20).ToList();
        Avalonia.Animation.Easings.Easing ease = opening ? new Avalonia.Animation.Easings.CubicEaseOut() : new SettleEasing();
        double lastPanel = 0, lastWord = 0, width = opening ? 26 : 422;
        var word = StatusMorph.Along(advances, width, 20, 40, opening ? 0 : 1);
        // The panel's right edge stands still on screen, so places are measured from it.
        Point OnScreen((Point At, double Angle) place, double wide) => new(place.At.X - wide, place.At.Y);
        for (var frame = 1; frame <= 30; frame++)
        {
            var time = Math.Min(1, frame / 60.0 / 0.36);
            var way = ease.Ease(time);
            var next = opening ? 26 + (396 * way) : 422 - (396 * way);
            var drag = StatusMorph.Drag(time);
            var moved = StatusMorph.Along(advances, next, 20, 40, opening ? drag : 1 - drag);
            if (Math.Abs(next - width) > 1)
            {
                lastPanel = time;
            }
            if (word.Zip(moved).Any(pair => Point.Distance(OnScreen(pair.First, width), OnScreen(pair.Second, next)) > 1))
            {
                lastWord = time;
            }
            (word, width) = (moved, next);
        }
        Assert.True(lastWord <= lastPanel + 0.001, $"the word still moves at {lastWord}, the panel stopped at {lastPanel}");
        Assert.Equal(1, StatusMorph.Drag(1));
    }
}
