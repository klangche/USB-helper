using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.Detection;

namespace UsbHelper.App.Tests;

/// <summary>A text box is seen as a box: the company name field had no frame and no fill (owner 2026-12-26).</summary>
[Collection("Headless")]
public class TextBoxVisibleTests
{
    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task TextBoxesHaveAFrameButTheLogDoesNot(string mode)
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(() =>
        {
            var window = new MainWindow { DataContext = new MainViewModel(new ComputerIdentity(null, null, null)), Width = 1100, Height = 900 };
            window.Show();
            Avalonia.Application.Current!.RequestedThemeVariant = mode == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light;
            Dispatcher.UIThread.RunJobs();
            var shell = window.GetVisualDescendants().OfType<DesignShell>().Single();

            Border Frame(int page, Func<TextBox, bool> which)
            {
                shell.FindControl<ListBox>("Nav")!.SelectedIndex = page;
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var box = window.GetVisualDescendants().OfType<TextBox>().First(t => t.IsEffectivelyVisible && which(t));
                return box.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PART_BorderElement");
            }

            var company = Frame(4, t => t is not ContinuousLog);
            Assert.True(Assert.IsAssignableFrom<ISolidColorBrush>(company.BorderBrush).Color.A > 0);
            Assert.Equal(default, Frame(2, t => t is ContinuousLog).BorderThickness);
            window.Close();
        }, CancellationToken.None);
    }
}
