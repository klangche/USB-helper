using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using UsbHelper.App.Update;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.Diagnostics;

namespace UsbHelper.App.Tests.Update;

/// <summary>The update popup neither grows nor moves while it downloads, gets ready, fails or is cancelled (#1202).</summary>
[Collection("Headless")]
public class UpdatePopupSizeTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ThePopupAndItsButtonStayPut(bool badChecksum)
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        var folder = Directory.CreateTempSubdirectory("usbhelper-update-size-tests-").FullName;
        await session.Dispatch(async () =>
        {
            var model = new UpdateViewModel(UpdateViewModelTests.GitHub(badChecksum: badChecksum).Client(), "0.5.0", UpdateKind.Msi,
                folder, _ => { }, _ => { }, new EventLog(), TimeSpan.FromSeconds(60));
            var window = new MainWindow { Width = 1100, Height = 700 };
            window.ThemeDialogs(design: true);
            window.Show();
            await model.CheckAsync();
            var popup = new UpdateWindow { DataContext = model };
            popup.Show(window);

            (Size, Rect) Layout()
            {
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var button = popup.GetVisualDescendants().OfType<Button>().First(b => b.IsEffectivelyVisible && b.Content is Panel); // the update button, not a scroll bar's
                // Placed against the popup, which is centred: in the window it is still sliding in while the test reads it.
                return (popup.Bounds.Size, new Rect(button.TranslatePoint(default, popup)!.Value, button.Bounds.Size));
            }

            var offered = Layout();
            Assert.Equal("Update", model.StableText);
            Assert.Equal("0.5.0", model.CurrentVersion);
            Assert.Equal("0.6.0", model.NewVersions);
            await model.InstallAsync(stable: true);
            Assert.Equal(!badChecksum, model.IsReady);
            Assert.Equal(badChecksum ? "Update" : "Update and restart", model.StableText);
            Assert.Equal(offered, Layout());
            model.Cancel.Execute(null);
            Assert.Equal(offered, Layout());
            window.Close();
            // A returned value makes Dispatch await the whole body; without one the test ends at its first await.
            return true;
        }, CancellationToken.None);
        Directory.Delete(folder, recursive: true);
    }
}
