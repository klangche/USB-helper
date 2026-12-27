using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace UsbHelper.App.Tests;

/// <summary>Every page's scrollbar stands at the same place by the card's right edge, clear of the content (owner 2026-12-25).</summary>
[Collection("Headless")]
public class ScrollBarPlaceTests
{
    [Fact]
    public async Task EveryPageScrollsAtTheSamePlaceAndCoversNothing()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(() =>
        {
            var shell = new DesignShell();
            var window = new Window { Content = shell, Width = 1100, Height = 420 };
            window.Show();
            var tabs = shell.FindControl<TabControl>("Tabs")!;
            tabs.PageTransition = null; // Otherwise the page before stays in the first presenter.
            var seen = new List<string>();
            for (var tab = 0; tab < tabs.ItemCount; tab++)
            {
                tabs.SelectedIndex = tab;
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var card = tabs.GetVisualDescendants().OfType<Control>().First(control => control.Name == "PART_SelectedContentHost");
                var edge = card.TranslatePoint(new Point(card.Bounds.Width, 0), window)!.Value.X;
                foreach (var scroller in card.GetVisualDescendants().OfType<ScrollViewer>().Where(each => each.IsEffectivelyVisible && each.Bounds.Height > 40
                    // The Tests page's live log is a small box of its own on the page; its bar stands in that box.
                    && !each.GetVisualAncestors().OfType<Control>().Any(ancestor => ancestor.Name == "LogCard")))
                {
                    var right = scroller.TranslatePoint(new Point(scroller.Bounds.Width, 0), window)!.Value.X;
                    seen.Add($"{tab}: {edge - right:0}");
                }
            }
            // Every page that scrolls was looked at: the tree, Tests, the log, USB standards, Export and Settings.
            Assert.Equal(6, seen.Select(place => place.Split(':')[0]).Distinct().Count());
            // A long log: the text stops before the scrollbar starts.
            tabs.SelectedIndex = 2;
            Dispatcher.UIThread.RunJobs();
            var box = shell.GetVisualDescendants().OfType<ContinuousLog>().Single(each => each.Name == "Entries");
            AssertClear(box);
            void AssertClear(ContinuousLog box)
            {
                box.Text = string.Join("\n", Enumerable.Repeat(string.Join(" ", Enumerable.Repeat("word", 80)), 60));
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var text = box.GetVisualDescendants().OfType<TextPresenter>().Single();
                var bar = box.GetVisualDescendants().OfType<ScrollBar>().Single(each => each.Orientation == Avalonia.Layout.Orientation.Vertical);
                Assert.True(text.TranslatePoint(new Point(text.Bounds.Width, 0), window)!.Value.X <= bar.TranslatePoint(default, window)!.Value.X);
            }
            Assert.All(seen, place => Assert.EndsWith(": 1", place)); // Inside the card's 1 px border.
            // The live log on the Tests page is kept clear too.
            tabs.SelectedIndex = 1;
            Dispatcher.UIThread.RunJobs();
            window.Height = 1400;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var live = shell.GetVisualDescendants().OfType<ContinuousLog>().Single(each => each.Name == "Live");
            AssertClear(live);
            window.Close();
        }, CancellationToken.None);
    }
}
