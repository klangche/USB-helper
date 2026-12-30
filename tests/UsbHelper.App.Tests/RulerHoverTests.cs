using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace UsbHelper.App.Tests;

/// <summary>Each icon and number on the ruler has its own hint, and it goes away when the pointer leaves it (owner 2026-12-25).</summary>
[Collection("Headless")]
public class RulerHoverTests
{
    [Fact]
    public async Task AnIconOnASharedLineNamesOnlyItself()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(() =>
        {
            var head = new TierBar { IsHeader = true, Lines = [new RulerLine(4, false, "M")] };
            var hints = head.GetVisualChildren().OfType<Border>().Select(spot => (string)ToolTip.GetTip(spot)!).ToList();
            var words = new[] { KindGlyph.Camera, KindGlyph.Microphone, KindGlyph.Speaker }.Select(glyph => KindGlyphs.Words([glyph])).ToList();
            Assert.Equal(4, hints.Count);
            Assert.All(words, word => Assert.Contains(word, hints[0])); // The number names all of them.
            for (var i = 0; i < 3; i++)
            {
                Assert.Equal(words[i], hints[i + 1].Split(':')[0]);
            }
        }, CancellationToken.None);
    }

    [Fact]
    public async Task TheHintFollowsThePointerAndLetsGo()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(() =>
        {
            var head = new TierBar
            {
                IsHeader = true,
                Width = 126,
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top,
                Lines = [new RulerLine(4, false, "C"), new RulerLine(5, false, null)],
            };
            var window = new Window { Content = head, Width = 400, Height = 300 };
            window.Show();
            head.IsVisible = true; // Outside the new design the ruler hides itself.
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var spots = head.GetVisualChildren().OfType<Border>().ToList();
            Assert.Equal(4, spots.Count); // Two lines, each with its number and its icon.
            Assert.Equal(2, spots.Select(spot => ToolTip.GetTip(spot)).Distinct().Count());
            foreach (var spot in spots)
            {
                ToolTip.SetShowDelay(spot, 0);
            }
            void Point(Control at)
            {
                window.MouseMove(at.TranslatePoint(new Point(at.Bounds.Width / 2, at.Bounds.Height / 2), window)!.Value);
                Dispatcher.UIThread.RunJobs();
            }
            Point(spots[1]);
            Assert.True(ToolTip.GetIsOpen(spots[1]));
            Point(spots[3]);
            Assert.False(ToolTip.GetIsOpen(spots[1]));
            Assert.True(ToolTip.GetIsOpen(spots[3]));
            window.MouseMove(new Point(300, 200));
            Dispatcher.UIThread.RunJobs();
            Assert.DoesNotContain(spots, ToolTip.GetIsOpen);
            window.Close();
        }, CancellationToken.None);
    }
}
