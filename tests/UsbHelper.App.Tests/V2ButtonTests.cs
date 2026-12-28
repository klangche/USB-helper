using Avalonia;
using Avalonia.Animation;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace UsbHelper.App.Tests;

/// <summary>The V2 buttons and the page card (design/THEME.md, "Buttons").</summary>
[Collection("Headless")]
public class V2ButtonTests
{
    private static Window Shown(Control content)
    {
        var window = new Window { Content = content, Width = 600, Height = 400 };
        window.Styles.Add(new StyleInclude(new Uri("avares://UsbHelper/")) { Source = new Uri("avares://UsbHelper/V2Theme.axaml") });
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static ContentPresenter Face(Button button) =>
        button.GetVisualDescendants().OfType<ContentPresenter>().First(each => each.Name == "PART_ContentPresenter");

    [Fact]
    public async Task AButtonIsLiftedWhenItCanBePressedAndFlatWhenItCannot()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(() =>
        {
            var on = new Button { Content = "On" };
            var off = new Button { Content = "Off", IsEnabled = false };
            var plain = new Button { Content = "Plain", Classes = { "plain" }, Background = Brushes.Transparent };
            var window = Shown(new StackPanel { Children = { on, off, plain } });

            Assert.NotEqual(default, Face(on).BoxShadow);
            Assert.Equal(Colors.White, Assert.IsAssignableFrom<ISolidColorBrush>(Face(on).Background).Color);
            Assert.Equal(default, Face(off).BoxShadow);
            Assert.Equal(default, Face(plain).BoxShadow);
            window.Close();
        }, CancellationToken.None);
    }

    // Avalonia shows every other page in a second presenter while pages have a transition.
    [Fact]
    public async Task EveryPageSitsOnTheCardAlsoAfterATabSwitch()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(() =>
        {
            var tabs = new TabControl { Name = "Tabs", PageTransition = new CrossFade(TimeSpan.FromMilliseconds(1)) };
            tabs.Items.Add(new TabItem { Header = "a", Content = new TextBlock { Text = "a" } });
            tabs.Items.Add(new TabItem { Header = "b", Content = new TextBlock { Text = "b" } });
            var window = Shown(tabs);

            var hosts = tabs.GetVisualDescendants().OfType<ContentPresenter>()
                .Where(each => each.Name is "PART_SelectedContentHost" or "PART_SelectedContentHost2").ToList();
            Assert.Equal(2, hosts.Count);
            Assert.All(hosts, host => Assert.Equal(new CornerRadius(20), host.CornerRadius));
            window.Close();
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ThisComputerReadsAsOneSentenceInBothStates()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(() =>
        {
            var shell = new DesignShell();
            var window = new Window { Content = shell, Width = 1280, Height = 720 };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var toggle = shell.GetLogicalDescendants().OfType<ToggleButton>().Single(each => each.Classes.Contains("thiscomputer"));

            Color Face()
            {
                Dispatcher.UIThread.RunJobs();
                return Assert.IsAssignableFrom<ISolidColorBrush>(Assert.IsType<ContentPresenter>(Drawn(toggle), exactMatch: false).Background).Color;
            }
            var off = Face();
            Assert.Equal("This computer, not measured", AutomationProperties.GetName(toggle));
            toggle.IsChecked = true;
            Assert.Equal("This computer, measured", AutomationProperties.GetName(toggle));
            Assert.Equal(off, Face()); // Never blue (owner 2026-12-26).
            window.Close();
        }, CancellationToken.None);
    }

    // The Tests page has styles of its own for its pickers and its switch: they must not beat the V2 ones.
    [Fact]
    public async Task TheTestsPagePickersAndSwitchTakeTheV2Look()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(() =>
        {
            var page = new TestsView();
            var window = Shown(page);

            window.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            var pick = page.GetVisualDescendants().OfType<Button>().First(each => each.Classes.Contains("pick"));
            // Without a view model the pickers are hidden, and a hidden control is not styled by itself.
            pick.ApplyStyling();
            Assert.Equal(Colors.White, Assert.IsAssignableFrom<ISolidColorBrush>(pick.Background).Color);
            var choices = page.GetLogicalDescendants().OfType<ListBox>().Single(each => each.Classes.Contains("segmented"));
            Assert.Equal(Colors.Transparent, Assert.IsAssignableFrom<ISolidColorBrush>(choices.Background).Color);
            window.Close();
        }, CancellationToken.None);
    }

    // What a press shrinks: the face inside a button or chip, or the whole row of a list.
    private static Control Drawn(Control target) => target is ListBoxItem ? target
        : target.GetVisualDescendants().OfType<Control>().First(each => each.Name == (target.Classes.Contains("chip") ? "ChipBorder" : "PART_ContentPresenter"));

    [Fact]
    public async Task AClickOnTheVeryEdgeOfAWideButtonStillCounts()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(() =>
        {
            var button = new Button { Content = "Wide", Width = 400, Height = 44 };
            var chip = new CheckBox { Content = "Chip", Classes = { "chip" }, Width = 400 };
            var window = Shown(new StackPanel { Children = { button, chip } });
            window.UpdateLayout();
            var clicks = 0;
            button.Click += (_, _) => clicks++;
            chip.Click += (_, _) => clicks++;

            foreach (var target in new Control[] { button, chip })
            {
                foreach (var x in new[] { 1d, 399 })
                {
                    var at = target.TranslatePoint(new Point(x, target.Bounds.Height / 2), window)!.Value;
                    window.MouseDown(at, MouseButton.Left);
                    Dispatcher.UIThread.RunJobs();
                    window.MouseUp(at, MouseButton.Left);
                    Dispatcher.UIThread.RunJobs();
                }
            }

            Assert.Equal(4, clicks);
            window.Close();
        }, CancellationToken.None);
    }

    // Transparent is see-through white, so fading to it flashed light on the page just left (owner 2026-12-26).
    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public async Task TheSideMenuFadesWithinItsOwnColour(string theme)
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(() =>
        {
            var row = new ListBoxItem { Content = "Setup" };
            var other = new ListBoxItem { Content = "Tests" };
            var nav = new ListBox { Classes = { "nav" }, Items = { row, other }, SelectedIndex = 0 };
            var window = Shown(nav);
            window.RequestedThemeVariant = theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light;
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();

            Color Fill(ListBoxItem item) => ((ISolidColorBrush)item.GetVisualDescendants().OfType<ContentPresenter>().First().Background!).Color;
            var chosen = Fill(row);
            var rest = Fill(other);
            Assert.Equal(0, rest.A);
            Assert.Equal((chosen.R, chosen.G, chosen.B), (rest.R, rest.G, rest.B));
            window.Close();
        }, CancellationToken.None);
    }

    [Fact]
    public async Task AButtonInsideAnotherControlKeepsThatControlsLook()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(() =>
        {
            var expander = new Expander { Header = "Header" };
            var time = new TimePicker();
            var cable = new Button
            {
                Classes = { "cable" },
                Template = new FuncControlTemplate<Button>((_, scope) => new Border { Name = "ring", Width = 20, Height = 20 }.RegisterInNameScope(scope)),
            };
            var window = Shown(new StackPanel { Children = { expander, time, cable } });
            window.UpdateLayout();

            Assert.Contains(expander.GetVisualDescendants().OfType<Control>(), each => each.Name == "ExpandCollapseChevron");
            Assert.DoesNotContain(time.GetVisualDescendants().OfType<Button>().First().GetVisualChildren(), each => each.GetType() == typeof(Panel));
            ((IPseudoClasses)cable.Classes).Set(":pressed", true);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(Matrix.CreateScale(0.97, 0.97), cable.GetVisualDescendants().OfType<Border>().First().RenderTransform?.Value);
            window.Close();
        }, CancellationToken.None);
    }

    // A real press with the pointer, on each kind of choice: the control must get :pressed from the framework itself.
    [Fact]
    public async Task APointerPressSinksButtonsAndChoices()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(() =>
        {
            Control[] targets =
            [
                new Button { Content = "Button" }, new ToggleButton { Content = "Toggle" }, new RadioButton { Content = "Radio", Classes = { "chip" } },
                new CheckBox { Content = "Check", Classes = { "chip" } }, new ListBoxItem { Content = "Segment" },
            ];
            var panel = new StackPanel();
            panel.Children.AddRange(targets.Take(4));
            panel.Children.Add(new ListBox { Items = { targets[4] } });
            var window = Shown(panel);
            window.UpdateLayout();

            foreach (var target in targets)
            {
                var drawn = Drawn(target);
                target.Transitions = drawn.Transitions = null;
                var at = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window)!.Value;
                window.MouseDown(at, MouseButton.Left);
                Dispatcher.UIThread.RunJobs();
                Assert.True(drawn.RenderTransform?.Value == Matrix.CreateScale(0.97, 0.97), $"{target.GetType().Name} did not go in");
                window.MouseUp(at, MouseButton.Left);
                Dispatcher.UIThread.RunJobs();
                Assert.True((drawn.RenderTransform?.Value ?? Matrix.Identity) == Matrix.Identity, $"{target.GetType().Name} did not come back");
            }
            window.Close();
        }, CancellationToken.None);
    }
}
