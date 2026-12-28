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

/// <summary>The HOST header is no row: no hover or selection colour, and it cannot be selected; the rows under it are (owner 2026-12-25).</summary>
[Collection("Headless")]
public class HostHoverTests
{
    [Fact]
    public async Task TheHostHeaderIsNoRow()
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
            // Neither the pointer nor the keyboard selects the header; the first row under it can be clicked.
            var tree = window.GetVisualDescendants().OfType<TreeView>().First(each => each.Name == "Tree");
            void Click(TreeViewItem row, MouseButton button)
            {
                var at = row.TranslatePoint(new Point(200, 12), window)!.Value;
                window.MouseDown(at, button);
                window.MouseUp(at, button);
                Dispatcher.UIThread.RunJobs();
            }
            // With nothing selected, Tab and Shift+Tab reach the first row under the header and leave the tree again.
            foreach (var modifiers in new[] { RawInputModifiers.None, RawInputModifiers.Shift })
            {
                var reached = new List<object?>();
                for (var press = 0; press < 80; press++)
                {
                    window.KeyPressQwerty(PhysicalKey.Tab, modifiers);
                    Dispatcher.UIThread.RunJobs();
                    reached.Add(window.FocusManager!.GetFocusedElement());
                }
                Assert.Contains(device, reached);
                Assert.DoesNotContain(host, reached);
                var into = reached.IndexOf(device);
                Assert.Contains(reached.Skip(into + 1), element => element is Visual visual && !tree.IsVisualAncestorOf(visual));
                Assert.True(reached.LastIndexOf(device) > into, "Tab comes round to the tree again");
            }
            Click(host, MouseButton.Left);
            Click(host, MouseButton.Right);
            Assert.Null(tree.SelectedItem);
            Click(device, MouseButton.Left);
            Assert.Same(device.DataContext, tree.SelectedItem);
            foreach (var key in new[] { PhysicalKey.ArrowUp, PhysicalKey.ArrowLeft, PhysicalKey.ArrowLeft, PhysicalKey.Home, PhysicalKey.ArrowUp })
            {
                window.KeyPressQwerty(key, RawInputModifiers.None);
                Dispatcher.UIThread.RunJobs();
                Assert.False(host.IsSelected, key.ToString());
                Assert.False(host.IsFocused, key.ToString());
            }
            viewModel.ShowAllPorts();
            Dispatcher.UIThread.RunJobs();
            // The way back to all ports: the selected row again, the empty space, or Esc.
            var ways = new (string Name, Action Do)[]
            {
                ("again", () =>
                {
                    Thread.Sleep(1000); // A second click, not a double-click.
                    Click(device, MouseButton.Left);
                }),
                ("empty", () =>
                {
                    window.MouseDown(tree.TranslatePoint(new Point(200, tree.Bounds.Height - 10), window)!.Value, MouseButton.Left);
                    window.MouseUp(tree.TranslatePoint(new Point(200, tree.Bounds.Height - 10), window)!.Value, MouseButton.Left);
                    Dispatcher.UIThread.RunJobs();
                }),
                ("esc", () =>
                {
                    window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
                    Dispatcher.UIThread.RunJobs();
                }),
            };
            foreach (var (name, clear) in ways)
            {
                Click(device, MouseButton.Left);
                Assert.True(viewModel.SelectedControllerId != null, $"{name}: one port's status");
                clear();
                Assert.True(tree.SelectedItem == null && viewModel.SelectedControllerId == null, $"{name}: all ports again");
            }
            // The arrows go on from the focused row afterwards, never up to the header.
            foreach (var key in new[] { PhysicalKey.ArrowDown, PhysicalKey.ArrowUp })
            {
                Click(device, MouseButton.Left);
                window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
                Dispatcher.UIThread.RunJobs();
                window.KeyPressQwerty(key, RawInputModifiers.None);
                Dispatcher.UIThread.RunJobs();
                Assert.False(host.IsSelected, key.ToString());
                if (key == PhysicalKey.ArrowDown)
                {
                    Assert.NotNull(tree.SelectedItem);
                    Assert.NotSame(device.DataContext, tree.SelectedItem);
                }
                viewModel.ShowAllPorts();
                Dispatcher.UIThread.RunJobs();
            }
            window.Close();
        }, CancellationToken.None);
    }
}
