using System.Collections.ObjectModel;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;

namespace UsbHelper.App.Tests;

[Collection("Headless")]
public class ContinuousLogTests
{
    [Fact]
    public async Task A_new_line_never_scrolls_the_page_to_the_log()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(() =>
        {
            var lines = new ObservableCollection<string>();
            var log = new ContinuousLog { Height = 100, Lines = lines };
            var page = new ScrollViewer { Content = new StackPanel { Children = { new Border { Height = 2000 }, log } } };
            var window = new Window { Width = 400, Height = 300, Content = page };
            window.Show();
            Dispatcher.UIThread.RunJobs();

            for (var i = 0; i < 20; i++)
            {
                lines.Add($"line {i}");
                Dispatcher.UIThread.RunJobs();
                log.ScrollToEnd();
                Dispatcher.UIThread.RunJobs();
            }

            Assert.Equal(0, page.Offset.Y);
            window.Close();
        }, CancellationToken.None);
    }
}
