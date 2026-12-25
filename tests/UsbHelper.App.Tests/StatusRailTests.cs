using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace UsbHelper.App.Tests;

/// <summary>The closed status rail is one big button; the open panel closes from its right edge, top to bottom.</summary>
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

            // Open, the button is the strip along the right edge, all the way down, and nothing of the content is under it.
            Assert.Equal(rail.Bounds.Height - 2, arrow.Bounds.Height, 1);
            var strip = arrow.TranslatePoint(default, rail)!.Value.X;
            Assert.Equal(rail.Bounds.Width - 1, strip + arrow.Bounds.Width, 1);
            Assert.True(open.TranslatePoint(new Point(open.Bounds.Width, 0), rail)!.Value.X <= strip, "the strip covers the content");
            Assert.True(arrow.Focusable);
            Click(rail, rail.Bounds.Width - 8, rail.Bounds.Height - 8); // the bottom of the edge
            Assert.False(arrow.IsChecked);
            window.Close();
            return true;
        }, CancellationToken.None);
    }
}
