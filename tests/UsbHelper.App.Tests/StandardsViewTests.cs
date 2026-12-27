using System.Text;
using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using UsbHelper.App.Report;
using UsbHelper.App.Standards;

namespace UsbHelper.App.Tests;

/// <summary>The USB standards page (owner 2026-12-27): it never scrolls sideways, and it never writes "router" on its own.</summary>
[Collection("Headless")]
public class StandardsViewTests
{
    [Fact]
    public async Task EveryRouterIsAUsb4RouterAndNothingScrollsSideways()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(() =>
        {
            var view = new StandardsView();
            var window = new Window { Content = view, Width = 640, Height = 500 };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var texts = view.GetVisualDescendants().OfType<TextBlock>()
                .Select(block => block.Inlines is { Count: > 0 } runs ? runs.Text : block.Text).Where(text => text != null).ToList();
            Assert.Contains(texts, text => text!.Contains("USB4 router", StringComparison.Ordinal));
            Assert.All(texts, text => Assert.DoesNotMatch(new Regex(@"(?<!USB4 )\brouters?\b", RegexOptions.IgnoreCase), text!));
            var scroll = view.FindControl<ScrollViewer>("Scroll")!;
            Assert.True(scroll.Extent.Width <= scroll.Viewport.Width);
            window.Close();
        }, CancellationToken.None);
    }

    // Search (owner 2026-12-27): "and" and "or", and words side by side come first.
    [Fact]
    public void SearchTakesAndOrAndRanksNearWordsFirst()
    {
        IReadOnlyList<IReadOnlyList<string>> page =
        [
            ["A charger gives power.", "The cable carries 100 W."],
            ["An e-marker cable for 240 W.", "Power from the cable."],
        ];

        Assert.Equal(1, StandardsSearch.Find(page, "cable and power")[0].Section);
        Assert.Equal((1, 0), StandardsSearch.Find(page, "emarker 240w") is var hits ? (hits[0].Section, hits[0].Passage) : default);
        Assert.Equal([0, 1], StandardsSearch.Find(page, "100w or 240w").Select(hit => hit.Section).Order());
        Assert.Empty(StandardsSearch.Find(page, "charger 240"));
        IReadOnlyList<IReadOnlyList<string>> hyphens = [["A full-featured USB-C e-marker."]];
        Assert.All(new[] { "full featured", "usb c", "usbc", "emarker", "e-marker", "usb-c" }, query => Assert.Single(StandardsSearch.Find(hyphens, query)));
    }

    // "Go to section" (owner 2026-12-27): every section has one button in the popup, and the PDF of the page is light
    // and complete whatever look the app has.
    [Fact]
    public async Task EverySectionIsInThePopupAndThePageExportsAsAPdf()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(() =>
        {
            var view = new StandardsView();
            var window = new Window { Content = view, Width = 900, Height = 600 };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var groups = (StackPanel)((Flyout)view.Resources["SectionsFlyout"]!).Content!;
            var choices = groups.Children.OfType<WrapPanel>().SelectMany(group => group.Children).Count();
            Assert.Equal(view.FindControl<StackPanel>("Sections")!.Children.Count, choices);
            Assert.Equal("Names", view.FindControl<Button>("GoTo")!.Content);

            var pdf = StandardsPdf.Make(new DateTime(2026, 12, 27));
            Assert.Equal("%PDF", Encoding.ASCII.GetString(pdf, 0, 4));
            var text = Encoding.Latin1.GetString(pdf);
            Assert.InRange(Regex.Matches(text, @"/Type /Page\b").Count, 5, 14);
            Assert.Contains("https://www.usb.org/", text);
            window.Close();
        }, CancellationToken.None);
    }
}
