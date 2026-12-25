using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace UsbHelper.App.Tests;

/// <summary>The tier text stands in one column: every form of it starts at the same place (owner 2026-12-25).</summary>
[Collection("Headless")]
public class TierColumnTests
{
    [Fact]
    public async Task EveryFormOfTheTierTextIsAsWideAsTheLongest()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(() =>
        {
            string[] texts = ["Tier 2+1", "Tier 3+1, 1 hub in front", "Tier 4+1, 2 hubs in front", "Tier 3"];
            var rows = texts.Select(text => new TierTextBlock { Text = text, FontFeatures = [Avalonia.Media.FontFeature.Parse("tnum")] }).ToList();
            var panel = new StackPanel();
            panel.Children.AddRange(rows.Select(row => new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Children = { row } }));
            var window = new Window { Content = panel, Width = 600, Height = 300 };
            window.Show();
            Dispatcher.UIThread.RunJobs();

            Assert.Single(rows.Select(row => row.Bounds.Width).Distinct());
            Assert.True(rows[0].Bounds.Width > 0);
            window.Close();
        }, CancellationToken.None);
    }
}
