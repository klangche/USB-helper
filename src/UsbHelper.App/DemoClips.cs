using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using UsbHelper.App.ViewModels;

namespace UsbHelper.App;

/// <summary>
/// <c>--tab demomotion</c>: the README clip of the system the app runs on (owner 2026-12-26). Only a screenshot run gets here.
/// macOS shows the Setup page at work, Windows walks through the pages of the side menu, Linux shows the Tests page. Every clip
/// ends where it started, so it loops.
/// </summary>
public partial class MainWindow
{
    // How long after an event the screen may still move. The rest of a pause is one still frame, not recorded again and again.
    private const long DemoSettle = 800;

    private Task RecordDemo(DesignShell shell, string name) =>
        OperatingSystem.IsMacOS() ? RecordSetupDemo(shell, name)
        : OperatingSystem.IsWindows() ? RecordPagesDemo(shell, name)
        : RecordTestsDemo(shell, name);

    // Untick every system, measure this computer, open the panel to read the verdict, fold the tree, and all back again.
    private async Task RecordSetupDemo(DesignShell shell, string name)
    {
        if (DataContext is not MainViewModel model)
        {
            return;
        }
        var ticked = model.PlatformGroups.SelectMany(group => group.Chips).Where(chip => chip.IsChecked).ToList();
        var events = new List<(int, Action)>();
        var at = 1500;
        void Then(int pause, Action action)
        {
            events.Add((at, action));
            at += pause;
        }
        void Fold(bool open)
        {
            foreach (var node in this.GetVisualDescendants().OfType<TreeViewItem>().Select(item => item.DataContext)
                .OfType<NodeViewModel>().Where(node => node.CanExpand).ToList())
            {
                node.IsExpanded = open;
            }
        }
        Then(1500, () => shell.ShowSystems(true));
        ticked.ForEach(chip => Then(700, () => chip.IsChecked = false));
        Then(800, () => { });
        Then(2000, () => shell.ShowSystems(false));
        Then(3000, () => model.IncludeThisComputer = true);
        Then(4000, () => shell.SetRail(true));
        Then(1500, () => shell.SetRail(false));
        Then(2000, () => Fold(false));
        Then(2000, () => Fold(true));
        Then(1500, () => model.IncludeThisComputer = false);
        Then(1500, () => ticked.ForEach(chip => chip.IsChecked = true));
        await Record(name, at, DemoSettle, picture => DrawMenu(picture, shell), [.. events]);
    }

    private async Task RecordPagesDemo(DesignShell shell, string name)
    {
        var pages = new[] { "Tests", "Log", "USB standards", "Export", "Settings", "Setup" };
        var events = pages.Select((page, i) => (1500 + (i * 1800), (Action)(() => shell.ShowTab(page)))).ToArray();
        await Record(name, 1500 + (pages.Length * 1800), DemoSettle, null, events);
    }

    // Preview, then the duration test, scrolled to the end and back.
    private async Task RecordTestsDemo(DesignShell shell, string name)
    {
        shell.ShowTab("Tests");
        await Task.Delay(TimeSpan.FromSeconds(1));
        var views = this.GetVisualDescendants().OfType<TestsView>().FirstOrDefault(view => view.IsEffectivelyVisible)
            ?? throw new IOException("--tab demomotion: no Tests page.");
        var choice = views.FindControl<ListBox>("Switch")!;
        // The page that scrolls furthest once the duration test shows.
        ScrollViewer Page() => this.GetVisualDescendants().OfType<ScrollViewer>().Where(s => s.IsEffectivelyVisible)
            .MaxBy(s => s.Extent.Height - s.Viewport.Height)!;
        var events = new List<(int, Action)> { (2000, () => choice.SelectedIndex = 1) };
        var at = 4000;
        const int steps = 40;
        foreach (var down in new[] { true, false })
        {
            for (var i = 1; i <= steps; i++)
            {
                var part = (double)(down ? i : steps - i) / steps;
                events.Add((at, () =>
                {
                    var page = Page();
                    page.Offset = page.Offset.WithY(part * Math.Max(0, page.Extent.Height - page.Viewport.Height));
                }
                ));
                at += 60;
            }
            at += 1500;
        }
        events.Add((at, () => choice.SelectedIndex = 0));
        await Record(name, at + 1500, DemoSettle, null, [.. events]);
    }

    // The open menu is its own window, so it is not in the picture of the main window: it is drawn over the frame, centred on
    // the tabs as it opens (OpenCentred).
    private void DrawMenu(RenderTargetBitmap picture, DesignShell shell)
    {
        if (shell.OpenSystemsMenu is not { } menu || Content is not Visual root
            || shell.MenuArea.TranslatePoint(new Rect(shell.MenuArea.Bounds.Size).Center, root) is not { } centre)
        {
            return;
        }
        var size = menu.Bounds.Size;
        using var drawn = new RenderTargetBitmap(new PixelSize((int)Math.Ceiling(size.Width), (int)Math.Ceiling(size.Height)));
        drawn.Render(menu);
        using var context = picture.CreateDrawingContext(false);
        context.DrawImage(drawn, new Rect(centre.X - (size.Width / 2), centre.Y - (size.Height / 2), size.Width, size.Height));
    }
}
