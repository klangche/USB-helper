using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace UsbHelper.App.Tests;

/// <summary>The page card starts where the buttons above it do, and the status panel ends where their row does.</summary>
[Collection("Headless")]
public class PageEdgeTests
{
    [Fact]
    public async Task ThePageCardAndTheStatusPanelKeepTheEdgesOfTheTopRow()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(() =>
        {
            var shell = new DesignShell();
            var window = new Window { Content = shell, Width = 1100, Height = 700 };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            var tabs = shell.FindControl<TabControl>("Tabs")!;
            var judging = shell.FindControl<StackPanel>("Judging")!;
            var rail = shell.FindControl<Border>("StatusRail")!;
            var card = tabs.GetVisualDescendants().OfType<Control>().First(control => control.Name == "PART_SelectedContentHost");

            double Left(Control control) => control.TranslatePoint(default, window)!.Value.X;
            var row = (Control)judging.Parent!;
            Assert.Equal(Left(judging), Left(card));
            Assert.Equal(Left(row) + row.Bounds.Width, Left(rail) + rail.Bounds.Width);
            window.Close();
        }, CancellationToken.None);
    }
}
