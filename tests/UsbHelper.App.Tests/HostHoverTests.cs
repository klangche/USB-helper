using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.Detection;

namespace UsbHelper.App.Tests;

/// <summary>The HOST header takes no hover or selection colour; the device rows do (owner 2026-12-25).</summary>
[Collection("Headless")]
public class HostHoverTests
{
    [Fact]
    public async Task OnlyDeviceRowsAreColouredUnderThePointer()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(() =>
        {
            var viewModel = new MainViewModel(new ComputerIdentity(null, null, null));
            using var example = new StreamReader(typeof(MainWindow).Assembly.GetManifestResourceStream("example-mac.json")!);
            viewModel.ShowExample(example.ReadToEnd());
            var window = new MainWindow { DataContext = viewModel, Width = 1100, Height = 700 };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var rows = window.GetVisualDescendants().OfType<TreeViewItem>().ToList();
            var host = rows.First(row => row.DataContext is NodeViewModel { IsHost: true });
            var device = rows.First(row => row.DataContext is NodeViewModel { IsHost: false });
            Color? Under(TreeViewItem row)
            {
                var box = row.GetVisualDescendants().OfType<Border>().First(border => border.Name == "PART_LayoutRoot");
                window.MouseMove(box.TranslatePoint(new Point(200, 12), window)!.Value);
                Dispatcher.UIThread.RunJobs();
                Assert.Contains(":pointerover", row.Classes);
                return (box.Background as ISolidColorBrush)?.Color;
            }
            Assert.Equal(Colors.Transparent, Under(host));
            Assert.NotEqual(Colors.Transparent, Under(device));
            host.IsSelected = true;
            Assert.Equal(Colors.Transparent, Under(host));
            window.Close();
        }, CancellationToken.None);
    }
}
