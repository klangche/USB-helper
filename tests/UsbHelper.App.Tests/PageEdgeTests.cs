using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace UsbHelper.App.Tests;

/// <summary>On every page the card starts where the header row does, rises into that row's room everywhere but Setup, and keeps the same right edge, and the status panel ends where that row does.</summary>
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
            // Measured after the page has moved, not during it.
            shell.FindControl<HeaderFold>("Header")!.Transitions = null;
            tabs.PageTransition = null;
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
            // Setup keeps the header row; every other page starts higher, all at the same place.
            var header = shell.FindControl<HeaderFold>("Header")!;
            Assert.Single(tops.Skip(1).Distinct());
            Assert.True(tops[1] < tops[0]);
            Assert.Equal(HeaderFold.FoldedHeight, header.Bounds.Height);
            window.Close();
        }, CancellationToken.None);
    }
}
