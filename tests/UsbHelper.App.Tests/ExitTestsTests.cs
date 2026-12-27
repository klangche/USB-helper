using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.Detection;

namespace UsbHelper.App.Tests;

/// <summary>A running Duration test is not stopped by a stray click: every way out asks first (#1300).</summary>
[Collection("Headless")]
public class ExitTestsTests
{
    [Theory]
    [InlineData("sidebar")]
    [InlineData("preview")]
    [InlineData("menu exit")]
    [InlineData("close, always closes")]
    public async Task EveryWayOutAsksAndStayKeepsTheTestRunning(string way)
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(() =>
        {
            var model = new MainViewModel(new ComputerIdentity(null, null, null));
            var window = new MainWindow { DataContext = model };
            window.Show();
            void Run() => Dispatcher.UIThread.RunJobs();
            Run();
            var shell = window.GetVisualDescendants().OfType<DesignShell>().Single();
            var nav = shell.FindControl<ListBox>("Nav")!;
            var tabs = shell.FindControl<TabControl>("Tabs")!;
            nav.SelectedIndex = 1;
            Run();
            var view = window.GetVisualDescendants().OfType<TestsView>().First(v => v.IsEffectivelyVisible);
            var switcher = view.FindControl<ListBox>("Switch")!;
            switcher.SelectedIndex = 1;
            var tests = model.Tests;
            tests.Speed = true;
            tests.StartCommand.Execute(null);
            Run();
            model.Settings.ClosesOnClose = way == "close, always closes";

            void Leave()
            {
                switch (way)
                {
                    case "sidebar": nav.SelectedIndex = 2; break;
                    case "preview": switcher.SelectedIndex = 0; break;
                    case "menu exit": model.ExitCommand.Execute(null); break;
                    default: Assert.True(window.KeepOpenOnClose()); break;
                }
                Run();
            }
            ExitTestsDialog Question() => Assert.Single(window.Dialogs.GetVisualDescendants().OfType<ExitTestsDialog>());
            void Answer(string content)
            {
                Question().GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, content))
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Run();
                Run();
            }

            Leave();
            // Enter on the question keeps the test: Stay has the focus.
            Assert.Equal("Stay", (window.FocusManager!.GetFocusedElement() as Button)?.Content);
            Assert.Contains(Question().GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "15:00 remaining of the test.");
            Answer("Stay");
            Assert.True(tests.IsRunning);
            Assert.True(window.IsVisible);
            Assert.Equal((1, 1, 1), (tabs.SelectedIndex, nav.SelectedIndex, switcher.SelectedIndex));

            Leave();
            Answer("Exit tests");
            Assert.False(tests.IsRunning);
            if (way == "sidebar")
            {
                Assert.Equal((2, 2), (tabs.SelectedIndex, nav.SelectedIndex));
            }
            else if (way == "preview")
            {
                Assert.Equal(0, switcher.SelectedIndex);
            }
            else
            {
                Assert.False(window.IsVisible);
            }
            window.Close();
        }, CancellationToken.None);
    }
}
