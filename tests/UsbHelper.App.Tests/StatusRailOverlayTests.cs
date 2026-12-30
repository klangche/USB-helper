using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace UsbHelper.App.Tests;

/// <summary>Open or closed, the status panel lies over the page and never moves it, on every page (owner 2026-12-24).</summary>
[Collection("Headless")]
public class StatusRailOverlayTests
{
    [Fact]
    public async Task OpeningTheRailMovesNothingOnAnyPageInANarrowOrAWideWindow()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(async () =>
        {
            foreach (var width in new[] { 900, 1900 })
            {
                var shell = new DesignShell();
                var window = new Window { Content = shell, Width = width, Height = 800 };
                window.Show();
                Dispatcher.UIThread.RunJobs();
                var tabs = shell.FindControl<TabControl>("Tabs")!;
                var arrow = shell.FindControl<ToggleButton>("RailToggle")!;
                var open = shell.FindControl<DockPanel>("RailOpen")!;
                var rail = shell.FindControl<Border>("StatusRail")!;
                Assert.False(open.IsVisible); // closed at start, in a wide window too
                rail.Transitions = null;
                shell.FindControl<HeaderFold>("Header")!.Transitions = null; // only what the panel moves counts
                tabs.PageTransition = null;

                Rect[] Look()
                {
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                    var page = tabs.GetVisualDescendants().OfType<Control>().First(control => control.Name == "PART_SelectedContentHost");
                    return [tabs.Bounds, page.Bounds];
                }

                void Toggle()
                {
                    var point = arrow.TranslatePoint(new Point(arrow.Bounds.Width / 2, arrow.Bounds.Height / 2), window)!.Value;
                    window.MouseDown(point, MouseButton.Left);
                    window.MouseUp(point, MouseButton.Left);
                }

                for (var tab = 0; tab < tabs.ItemCount; tab++)
                {
                    tabs.SelectedIndex = tab;
                    var before = Look();
                    var wasOpen = open.IsVisible;
                    Toggle();
                    // On closing, the content fades out before it goes. Awaiting lets the dispatcher run its timers.
                    for (var wait = 0; wasOpen && wait < 100 && open.IsVisible; wait++)
                    {
                        await Task.Delay(50);
                    }
                    var after = Look();
                    Assert.NotEqual(wasOpen, open.IsVisible);
                    Assert.Equal(before, after);
                    if (open.IsVisible)
                    {
                        // It lies over the page: its left edge is well inside it, and it is all in the window.
                        var left = rail.TranslatePoint(default, window)!.Value.X;
                        Assert.InRange(left, 0, tabs.TranslatePoint(new Point(tabs.Bounds.Width, 0), window)!.Value.X - 300);
                    }
                }
                window.Close();
            }
            return true;
        }, CancellationToken.None);
    }
}
