using System.Text;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using UsbHelper.App.Report;
using UsbHelper.App.Standards;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.Detection;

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

    // Built into the page (owner 2026-12-30): the text runs under the field and button, and starts below them.
    [Fact]
    public async Task TheTextRunsUnderTheFieldAndStartsBelowIt()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(() =>
        {
            var view = new StandardsView();
            var window = new Window { Content = view, Width = 640, Height = 500 };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var scroll = view.FindControl<ScrollViewer>("Scroll")!;
            var button = view.FindControl<Button>("GoTo")!;
            var first = view.FindControl<StackPanel>("Sections")!.Children[0];
            Assert.Equal(view.Bounds.Height, scroll.Bounds.Height);
            Assert.True(first.TranslatePoint(default, view)!.Value.Y >= button.TranslatePoint(new Point(0, button.Bounds.Height), view)!.Value.Y);
            // Tab goes button, field, page; a link reached going back up lands below the field.
            button.Focus(NavigationMethod.Tab);
            window.KeyPressQwerty(PhysicalKey.Tab, RawInputModifiers.None);
            Assert.True(view.FindControl<TextBox>("Query")!.IsFocused);
            scroll.ScrollToEnd();
            window.UpdateLayout();
            foreach (var link in view.GetVisualDescendants().OfType<HyperlinkButton>().Reverse())
            {
                link.Focus(NavigationMethod.Tab);
                window.UpdateLayout();
                Assert.True(link.TranslatePoint(default, view)!.Value.Y >= 70);
            }
            window.Close();
        }, CancellationToken.None);
    }

    // A click on a picture or a diagram opens its card (owner 2026-12-27); Esc or a click closes it.
    [Fact]
    public async Task AClickedPictureOpensItsCardLargeAndNothingScrollsBehind()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(() =>
        {
            var window = new MainWindow { DataContext = new MainViewModel(new ComputerIdentity(null, null, null)), Width = 1200, Height = 800 };
            window.Show();
            void Run(int ms = 0)
            {
                for (var i = 0; i < 5; i++) { Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); Thread.Sleep(ms / 5); AvaloniaHeadlessPlatform.ForceRenderTimerTick(); }
            }
            Run();
            var tabs = window.GetVisualDescendants().OfType<TabControl>().First(t => t.Items.OfType<TabItem>().Any(i => i.Header as string == "USB standards"));
            tabs.SelectedItem = tabs.Items.OfType<TabItem>().First(i => i.Header as string == "USB standards");
            Run();
            var view = window.GetVisualDescendants().OfType<StandardsView>().First();
            var scroll = view.FindControl<ScrollViewer>("Scroll")!;
            var n = 0;
            // The content is edited on its own, so any three cards with a drawing.
            var drawn = view.GetVisualDescendants().OfType<Border>().Where(b => b.Classes.Contains("part") && b.GetVisualDescendants().OfType<Border>().Any(c => c.Cursor != null)).Take(3).ToList();
            Assert.NotEmpty(drawn);
            foreach (var part in drawn)
            {
                part.BringIntoView();
                Run();
                var click = part.GetVisualDescendants().OfType<Border>().First(b => b.Cursor != null);
                var at = click.TranslatePoint(new Avalonia.Point(click.Bounds.Width / 2, Math.Min(click.Bounds.Height / 2, 60)), window)!.Value;
                var before = scroll.Offset;
                window.MouseDown(at, MouseButton.Left);
                window.MouseUp(at, MouseButton.Left);
                Run(1000);
                var open = window.Dialogs.Children.OfType<StandardsEnlarged>().Single();
                // It grows from the card's own place (owner 2026-12-28): the start lies exactly over the small card.
                var box = open.Children.OfType<Viewbox>().Single();
                var large = (Border)box.Child!;
                var start = open.AtSource().Value;
                Avalonia.Point AtStart(Avalonia.Point onCard) => large.TranslatePoint(onCard, box)!.Value.Transform(start) + box.Bounds.Position;
                var from = part.TranslatePoint(default, open)!.Value;
                var corner = AtStart(default);
                Assert.True(Math.Abs(corner.X - from.X) < 2 && Math.Abs(corner.Y - from.Y) < 2, $"starts at {corner}, the card is at {from}");
                Assert.InRange(AtStart(new Avalonia.Point(large.Bounds.Width, 0)).X - corner.X, part.Bounds.Width - 2, part.Bounds.Width + 2);
                window.MouseWheel(new Avalonia.Point(600, 400), new Avalonia.Vector(0, -5));
                Run();
                Assert.Equal(before, scroll.Offset);
                if (n == 0) { window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None); }
                else { window.MouseDown(new Avalonia.Point(600, 400), MouseButton.Left); window.MouseUp(new Avalonia.Point(600, 400), MouseButton.Left); }
                Run(100);
                Thread.Sleep(400); Run(100);
                Assert.Empty(window.Dialogs.Children.OfType<StandardsEnlarged>());
                n++;
            }
            window.Close();
        }, CancellationToken.None);
    }

    // A newer page takes the place of an open one (owner 2026-12-27).
    [Fact]
    public async Task ANewerPageFillsTheOpenOne()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(() =>
        {
            var before = StandardsContent.Current;
            var view = new StandardsView();
            var window = new Window { Content = view };
            window.Show();
            try
            {
                var yaml = new Regex("(?m)^  title: .*$").Replace(System.Text.Encoding.UTF8.GetString(before.Files[StandardsContent.FileName]), "  title: A newer title", 1);
                StandardsContent.Current = StandardsContent.Read(new Dictionary<string, byte[]>(before.Files) { [StandardsContent.FileName] = System.Text.Encoding.UTF8.GetBytes(yaml) });
                Dispatcher.UIThread.RunJobs();
                Assert.Contains(view.GetVisualDescendants().OfType<TextBlock>(), block => block.Text == "A newer title");
                Assert.Equal(before.Sections.Count, view.FindControl<StackPanel>("Sections")!.Children.Count);
            }
            finally
            {
                window.Close();
                StandardsContent.Current = before;
            }
        }, CancellationToken.None);
    }

    // The search field (owner 2026-12-28): typed into directly; a choice and the clear button put the results away.
    [Fact]
    public async Task TypingInTheSearchFieldListsWhatItFinds()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(() =>
        {
            var view = new StandardsView();
            var window = new Window { Content = view, Width = 640, Height = 500 };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var box = view.FindControl<TextBox>("Query")!;
            var results = view.FindControl<Border>("Results")!;
            var hits = view.FindControl<StackPanel>("Hits")!;
            box.Focus();
            window.KeyTextInput("usb");
            Dispatcher.UIThread.RunJobs();
            Assert.True(results.IsVisible);
            Assert.NotEmpty(hits.Children);
            Assert.True(box.IsFocused);
            // A new search starts at the top of its list (owner 2026-12-28).
            var list = (ScrollViewer)results.Child!;
            list.Offset = new Vector(0, 100);
            Dispatcher.UIThread.RunJobs();
            Assert.True(list.Offset.Y > 0);
            box.Text = "cable";
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(0, list.Offset.Y);
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Assert.False(results.IsVisible);
            var centre = box.TranslatePoint(new Point(20, box.Bounds.Height / 2), window)!.Value;
            window.MouseDown(centre, MouseButton.Left);
            window.MouseUp(centre, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Assert.True(results.IsVisible);
            // At the narrowest window the field stays inside the page.
            Assert.True(box.Bounds.Right <= view.Bounds.Width);
            window.Width = 360;
            Dispatcher.UIThread.RunJobs();
            Assert.True(box.Bounds.Right <= view.Bounds.Width);
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Assert.Equal("", box.Text);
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
            Assert.True(Regex.Matches(text, @"/Type /Page\b").Count > 1); // the content decides how many
            Assert.Contains("https://www.usb.org/", text);
            window.Close();
        }, CancellationToken.None);
    }
}
