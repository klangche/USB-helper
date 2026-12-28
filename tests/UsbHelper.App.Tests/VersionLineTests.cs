using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using UsbHelper.App.ViewModels;

namespace UsbHelper.App.Tests;

[Collection("Headless")]
public class VersionLineTests
{
    [Fact]
    public async Task AClickOnTheVersionCopiesTheNumber()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(async () =>
        {
            var about = new AboutViewModel();
            var line = new VersionLine { DataContext = about };
            var window = new Window { Content = line, Width = 400, Height = 200 };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var button = line.GetVisualDescendants().OfType<Button>().Single();
            var at = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;

            window.MouseDown(at, MouseButton.Left);
            window.MouseUp(at, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();

            Assert.Equal(about.Version, await window.Clipboard!.TryGetTextAsync());
            window.Close();
        }, CancellationToken.None);
    }
}
