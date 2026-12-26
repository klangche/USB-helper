using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace UsbHelper.App.Tests;

/// <summary>A scrollbar shows while the page scrolls and goes away after it (owner 2026-12-26).</summary>
[Collection("Headless")]
public class ScrollBarFadeTests
{
    [Fact]
    public async Task TheBarShowsWhileScrollingAndThenGoes()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(async () =>
        {
            var shell = new DesignShell();
            var window = new Window { Content = shell, Width = 1100, Height = 420 };
            window.Show();
            var tabs = shell.FindControl<TabControl>("Tabs")!;
            tabs.PageTransition = null;
            tabs.SelectedIndex = 1; // Tests: longer than this window.
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var card = tabs.GetVisualDescendants().OfType<Control>().First(control => control.Name == "PART_SelectedContentHost");
            var scroller = card.GetVisualDescendants().OfType<ScrollViewer>().First(each => each.IsEffectivelyVisible && each.Extent.Height > each.Viewport.Height);
            var bar = scroller.GetVisualDescendants().OfType<ScrollBar>().First(each => each.Orientation == Orientation.Vertical && each.TemplatedParent == scroller);
            async Task Wait(TimeSpan time)
            {
                await Task.Delay(time);
                Dispatcher.UIThread.RunJobs();
                AvaloniaHeadlessPlatform.ForceRenderTimerTick(60);
                Dispatcher.UIThread.RunJobs();
            }
            Assert.Equal(0, bar.Opacity);
            scroller.Offset = new Vector(0, 40);
            await Wait(TimeSpan.FromMilliseconds(400));
            Assert.Equal(1, bar.Opacity);
            await Wait(ScrollBarFade.Stays + TimeSpan.FromMilliseconds(200));
            await Wait(TimeSpan.FromMilliseconds(400));
            Assert.Equal(0, bar.Opacity);
            // A thumb dragged and then held still, with the pointer beside the bar, keeps it shown.
            scroller.Offset = default;
            await Wait(TimeSpan.FromMilliseconds(400));
            var thumb = bar.GetVisualDescendants().OfType<Thumb>().Single();
            var at = thumb.TranslatePoint(new Point(thumb.Bounds.Width / 2, thumb.Bounds.Height / 2), window)!.Value;
            window.MouseMove(at);
            window.MouseDown(at, MouseButton.Left);
            window.MouseMove(at + new Point(-200, 20));
            await Wait(ScrollBarFade.Stays + TimeSpan.FromMilliseconds(400));
            await Wait(TimeSpan.FromMilliseconds(400));
            Assert.Equal(1, bar.Opacity);
            window.MouseUp(at + new Point(-200, 20), MouseButton.Left);
            await Wait(ScrollBarFade.Stays + TimeSpan.FromMilliseconds(400));
            await Wait(TimeSpan.FromMilliseconds(400));
            Assert.Equal(0, bar.Opacity);
            window.Close();
            return true;
        }, CancellationToken.None);
    }
}
