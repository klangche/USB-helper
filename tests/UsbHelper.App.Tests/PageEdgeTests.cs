using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace UsbHelper.App.Tests;

/// <summary>On every page the card starts where the header row does and keeps the same right edge, and the status panel ends where that row does.</summary>
[Collection("Headless")]
public class PageEdgeTests
{
    [Fact]
    public async Task EveryPageKeepsTheSameEdgesAndTheStatusPanelThoseOfTheTopRow()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(() =>
        {
            var shell = new DesignShell();
            var window = new Window { Content = shell, Width = 1100, Height = 700 };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var tabs = shell.FindControl<TabControl>("Tabs")!;
            var judging = shell.FindControl<StackPanel>("Judging")!;
            var rail = shell.FindControl<Border>("StatusRail")!;
            var row = (Control)judging.Parent!;
            double Left(Control control) => control.TranslatePoint(default, window)!.Value.X;
            var rights = new List<double>();
            var tops = new List<double>();
            for (var tab = 0; tab < tabs.ItemCount; tab++)
            {
                tabs.SelectedIndex = tab;
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var card = tabs.GetVisualDescendants().OfType<Control>().First(control => control.Name == "PART_SelectedContentHost");
                Assert.Equal(Left(row), Left(card));
                tops.Add(card.TranslatePoint(default, window)!.Value.Y);
                rights.Add(Left(card) + card.Bounds.Width);
                Assert.Equal(Left(row) + row.Bounds.Width, Left(rail) + rail.Bounds.Width);
            }
            Assert.Single(rights.Distinct());
            Assert.Single(tops.Distinct()); // No page hops when the tab changes.
            window.Close();
        }, CancellationToken.None);
    }
}
