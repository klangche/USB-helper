using System.Text.RegularExpressions;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace UsbHelper.App.Tests;

/// <summary>A button never changes size between its states: off, on, hover, pressed, focus (owner 2026-12-23).
/// While pressed it goes in around its own centre, without moving (owner 2026-12-25).</summary>
[Collection("Headless")]
public partial class ButtonSizeTests
{
    private static readonly string[] States = ["", ":pointerover", ":pressed", ":focus", ":focus-visible"];

    [Fact]
    public async Task EveryKindOfButtonInTheNewDesignKeepsItsSizeInEveryState()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(ColorModeTests));
        await session.Dispatch(() =>
        {
            const string Label = "Intel and AMD computers";
            Button Styled(Button button, string? style)
            {
                button.Content = Label;
                if (style != null)
                {
                    button.Classes.Add(style);
                }
                return button;
            }
            Control[] buttons =
            [
                Styled(new Button(), null), Styled(new Button(), "popbtn"), Styled(new Button(), "refresh"), Styled(new DropDownButton(), null),
                Styled(new ToggleButton(), null), Styled(new ToggleButton(), "thiscomputer"), Styled(new ToggleButton(), "railtoggle"),
                Styled(new RadioButton(), "chip"), Styled(new CheckBox(), "chip"), Styled(new RadioButton(), null), Styled(new CheckBox(), null),
                new ListBoxItem { Content = Label },
            ];
            var panel = new WrapPanel();
            panel.Children.AddRange(buttons);
            var window = new Window { Content = panel, Width = 900, Height = 700 };
            window.Styles.Add(new StyleInclude(new Uri("avares://UsbHelper/")) { Source = new Uri("avares://UsbHelper/V2Theme.axaml") });
            window.Show();

            (Size, ITransform?) Look(Control button)
            {
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                return (button.DesiredSize, button.RenderTransform);
            }

            foreach (var button in buttons)
            {
                // The end of the movement is what is checked, not a frame on the way (Fluent eases a press).
                button.Transitions = null;
                var (size, _) = Look(button);
                // A list row moves as a whole; a button or chip moves only what it draws.
                var drawn = button is ListBoxItem or DropDownButton || button is RadioButton or CheckBox && !button.Classes.Contains("chip") ? button
                    : button.GetVisualDescendants().OfType<Control>().First(each => each.Name == (button.Classes.Contains("chip") ? "ChipBorder" : "PART_ContentPresenter"));
                drawn.Transitions = null;
                foreach (var on in button is ToggleButton ? new[] { false, true } : [false])
                {
                    if (button is ToggleButton toggle)
                    {
                        toggle.IsChecked = on;
                    }
                    foreach (var state in States)
                    {
                        if (state.Length > 0)
                        {
                            ((IPseudoClasses)button.Classes).Set(state, true);
                        }
                        var (now, _) = Look(button);
                        var transform = drawn.RenderTransform;
                        var where = $"{button.GetType().Name}.{string.Join('.', button.Classes)} checked={on} {state}";
                        Assert.True(size == now, $"{where}: {size} became {now}");
                        // Square check boxes and round radio buttons are not buttons; everything else sinks while pressed.
                        var sinks = state == ":pressed" && (button is not (RadioButton or CheckBox) || button.Classes.Contains("chip"));
                        var expected = sinks ? Matrix.CreateScale(0.97, 0.97) : Matrix.Identity;
                        Assert.True((transform?.Value ?? Matrix.Identity) == expected, $"{where}: {transform?.Value} instead of {expected}");
                        if (state.Length > 0)
                        {
                            ((IPseudoClasses)button.Classes).Set(state, false);
                        }
                    }
                }
            }
            window.Close();
        }, CancellationToken.None);
    }

    // The same rule for the styles that only apply inside a page or popup (the chips in Settings, Tests and Report):
    // no style for a state may set anything that takes room.
    [Fact]
    public void NoStateStyleSetsASizeOrAHeavierText()
    {
        var app = Path.Combine(Repository(), "src", "UsbHelper.App");
        string[] sizes = ["FontWeight", "FontSize", "Padding", "Margin", "Width", "Height", "MinWidth", "MinHeight", "RenderTransform"];
        var wrong = Directory.EnumerateFiles(app, "*.axaml", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .SelectMany(file => XDocument.Load(file).Descendants().Where(element => element.Name.LocalName == "Style"
                    && State().IsMatch((string?)element.Attribute("Selector") ?? "") && Buttonish().IsMatch((string?)element.Attribute("Selector") ?? ""))
                .SelectMany(style => style.Elements().Where(setter => sizes.Contains((string?)setter.Attribute("Property")) && (string?)setter.Attribute("Value") is not ("none" or "scale(0.97)"))
                    .Select(setter => $"{Path.GetFileName(file)}: {(string?)style.Attribute("Selector")} sets {(string?)setter.Attribute("Property")}")));

        Assert.Empty(wrong);
    }

    private static string Repository()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(folder!.FullName, "UsbHelper.slnx")))
        {
            folder = folder.Parent;
        }
        return folder.FullName;
    }

    [GeneratedRegex(":(checked|selected|pointerover|pressed|focus)")]
    private static partial Regex State();

    [GeneratedRegex("Button|CheckBox|ListBoxItem|TabItem|MenuItem")]
    private static partial Regex Buttonish();
}
