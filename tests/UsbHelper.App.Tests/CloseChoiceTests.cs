using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using UsbHelper.App.Settings;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.Detection;

namespace UsbHelper.App.Tests;

/// <summary>Closing the window asks: close or minimize, once or from now on (owner 2026-12-25).</summary>
[Collection("Headless")]
public class CloseChoiceTests
{
    [Fact]
    public async Task ClosingAsksAndAlwaysDoThisIsRemembered()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(() =>
        {
            var settings = new SettingsViewModel();
            var window = new MainWindow { DataContext = new MainViewModel(new ComputerIdentity(null, null, null), settings: settings) };
            var closed = false;
            window.Closed += (_, _) => closed = true;
            window.Show();
            Dispatcher.UIThread.RunJobs();

            CloseChoiceWindow Ask()
            {
                Assert.True(window.KeepOpenOnClose());
                Dispatcher.UIThread.RunJobs();
                return Assert.Single(window.Dialogs.GetVisualDescendants().OfType<CloseChoiceWindow>());
            }
            void Click(CloseChoiceWindow dialog, string button)
            {
                dialog.FindControl<Button>(button)!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Dispatcher.UIThread.RunJobs();
            }

            // Closed with neither: nothing happens. A second close does not stack a second popup.
            var dialog = Ask();
            Assert.Same(dialog, Ask());
            dialog.Close();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(WindowState.Normal, window.WindowState);
            Assert.Equal("Ask", settings.CloseAction);

            // Closed from the taskbar while minimized: the window comes back as it was, so the question is seen.
            window.WindowState = WindowState.Maximized;
            window.WindowState = WindowState.Minimized;
            dialog = Ask();
            Assert.Equal(WindowState.Maximized, window.WindowState);
            dialog.Close();
            Dispatcher.UIThread.RunJobs();
            window.WindowState = WindowState.Normal;

            // Minimize, once.
            Click(Ask(), "MinimizeButton");
            Assert.Equal(WindowState.Minimized, window.WindowState);
            Assert.Equal("Ask", settings.CloseAction);
            window.WindowState = WindowState.Normal;

            // Minimize, always: the next close does not ask.
            dialog = Ask();
            dialog.FindControl<CheckBox>("AlwaysBox")!.IsChecked = true;
            Click(dialog, "MinimizeButton");
            Assert.Equal("Minimize", settings.CloseAction);
            window.WindowState = WindowState.Normal;
            Assert.True(window.KeepOpenOnClose());
            Assert.Empty(window.Dialogs.GetVisualDescendants().OfType<CloseChoiceWindow>());
            Assert.Equal(WindowState.Minimized, window.WindowState);

            // Close, always, chosen back in Settings and then in the popup.
            settings.AsksOnClose = true;
            window.WindowState = WindowState.Normal;
            dialog = Ask();
            dialog.FindControl<CheckBox>("AlwaysBox")!.IsChecked = true;
            Click(dialog, "CloseButton");
            Assert.Equal("Close", settings.CloseAction);
            Assert.True(closed);
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ClosingFromCodeNeverAsks()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(() =>
        {
            var window = new MainWindow { DataContext = new MainViewModel(new ComputerIdentity(null, null, null)) };
            var closed = false;
            window.Closed += (_, _) => closed = true;
            window.Show();
            window.Close(); // File > Exit; an update and Quit shut the app down, which is not a person's close either.
            Dispatcher.UIThread.RunJobs();
            Assert.True(closed);
        }, CancellationToken.None);
    }

    [Fact]
    public void TheChoiceIsSaved()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var file = new SettingsFile(Path.Combine(folder.FullName, "settings.json"));
            SettingsViewModel.Load(file, new()).MinimizesOnClose = true;
            Assert.True(SettingsViewModel.Load(file, new()).MinimizesOnClose);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}
