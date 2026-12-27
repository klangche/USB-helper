using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;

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
}
