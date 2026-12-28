using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using UsbHelper.App.Resources;
using UsbHelper.App.ViewModels;

namespace UsbHelper.App;

/// <summary>The USB tree with its drawn lines, cable marks and kind menu, shared by every window that shows the tree.</summary>
public partial class TreeArea : UserControl
{
    private TreeViewItem? hostItem;

    public TreeArea()
    {
        InitializeComponent();
        // The HOST header is a heading, not a row (owner 2026-12-25): no hover or selection colour, and neither the pointer
        // nor the keyboard selects it. Clicking and hovering start at the rows under it.
        Tree.ContainerPrepared += (_, e) =>
        {
            var host = e.Container.DataContext is NodeViewModel { IsHost: true };
            e.Container.Classes.Set("host", host);
            hostItem = host ? e.Container as TreeViewItem : hostItem;
        };
        // Focus too: Tab comes in at the header (a header that could never take focus would trap Tab before the tree), is
        // passed on to the first row under it, and while focus is in the tree the arrows cannot go back up to the header.
        Tree.AddHandler(GotFocusEvent, (_, e) =>
        {
            if (hostItem == null)
            {
                return;
            }
            if (e.Source == hostItem)
            {
                hostItem.ContainerFromIndex(0)?.Focus(e.NavigationMethod);
            }
            else
            {
                hostItem.Focusable = false;
            }
        });
        Tree.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsKeyboardFocusWithinProperty && !Tree.IsKeyboardFocusWithin && hostItem != null)
            {
                hostItem.Focusable = true;
            }
        };
        Tree.AddHandler(PointerPressedEvent, (_, e) => e.Handled |= OnHostRow(e.Source) || Unselects(e), RoutingStrategies.Tunnel);
        Tree.AddHandler(KeyDownEvent, ShowAllByKey);
        Tree.AddHandler(KeyDownEvent, MoveFromFocusedRow, RoutingStrategies.Tunnel);
        Tree.AddHandler(PointerReleasedEvent, (_, e) => e.Handled |= OnHostRow(e.Source), RoutingStrategies.Tunnel);
        // Before the tree item, which would otherwise take Enter to expand or collapse.
        Tree.AddHandler(KeyDownEvent, OpenCableMarkByKey, RoutingStrategies.Tunnel);
        // #276: a device row's kind menu, by right-click and by Shift+F10 or the menu key.
        Tree.AddHandler(ContextRequestedEvent, OpenKindMenu, RoutingStrategies.Bubble);
        // Only controllers collapse (#142).
        Tree.AddHandler(TreeViewItem.CollapsedEvent, KeepOpen);
        Tree.AddHandler(ScrollViewer.ScrollChangedEvent, (_, e) =>
        {
            if (e.Source is ScrollViewer scroller)
            {
                RulerHead.RenderTransform = new TranslateTransform(0, -scroller.Offset.Y);
            }
        });
    }

    // #276: the kind menu of the device row the request came from; built each time, so only device rows have one.
    private void OpenKindMenu(object? sender, ContextRequestedEventArgs e)
    {
        if (e.Source is not Control { DataContext: NodeViewModel { IsDevice: true } item } source || DataContext is not MainViewModel viewModel)
        {
            return;
        }
        MenuItem Choice(string header, UsbHelper.Core.Detection.UsbDeviceKind? kind, bool enabled = true)
        {
            var choice = new MenuItem { Header = header, IsEnabled = enabled };
            choice.Click += (_, _) => viewModel.SelectKind(item.Id, kind);
            return choice;
        }
        var menu = new ContextMenu
        {
            ItemsSource = new object[]
            {
                new MenuItem { Header = Strings.KindMenu, IsEnabled = false },
                Choice(Strings.KindMenuCamera, UsbHelper.Core.Detection.UsbDeviceKind.Camera),
                Choice(Strings.KindMenuAudio, UsbHelper.Core.Detection.UsbDeviceKind.Audio),
                Choice(Strings.KindMenuBoth, UsbHelper.Core.Detection.UsbDeviceKind.CameraAndAudio),
                Choice(Strings.KindMenuNeither, UsbHelper.Core.Detection.UsbDeviceKind.Neither),
                Choice(Strings.KindMenuRemove, null, item.KindByUser),
            },
        };
        menu.Open(source);
        e.Handled = true;
    }

    // #266: hovering a port box shows its connector and highlights the path to it; leaving clears the highlight.
    private void PortBoxEntered(object? sender, PointerEventArgs e)
    {
        if (sender is Control { DataContext: NodeViewModel item } && DataContext is MainViewModel viewModel)
        {
            viewModel.HoverPort(item);
        }
    }

    private void PortBoxExited(object? sender, PointerEventArgs e) => (DataContext as MainViewModel)?.HoverPort(null);

    // With the header out, this is the way back to the status of all ports (owner rule: no feature disappears): click the
    // selected row again, click the empty space in the tree, or press Esc.
    private bool Unselects(PointerPressedEventArgs e)
    {
        if (DataContext is not MainViewModel { SelectedNode: { } selected } viewModel
            || !e.GetCurrentPoint(Tree).Properties.IsLeftButtonPressed || e.KeyModifiers != KeyModifiers.None || e.ClickCount > 1
            || e.Source is not Visual source)
        {
            return false;
        }
        // A row's own buttons, its mark badge and the scrollbar do their own work.
        if (source.GetSelfAndVisualAncestors().Any(each => each is Button or ScrollBar || (each as Control)?.Name == "MarkBadge"))
        {
            return false;
        }
        var row = source.FindAncestorOfType<TreeViewItem>(includeSelf: true);
        if (row != null && row.DataContext != selected)
        {
            return false;
        }
        viewModel.ShowAllPorts();
        return true;
    }

    private void ShowAllByKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && DataContext is MainViewModel { SelectedNode: not null } viewModel)
        {
            viewModel.ShowAllPorts();
            e.Handled = true;
        }
    }

    // With nothing selected the tree would move from its first item, the header: it moves from the focused row instead.
    private void MoveFromFocusedRow(object? sender, KeyEventArgs e)
    {
        if (e.Key is Key.Up or Key.Down or Key.Left or Key.Right && Tree.SelectedItem == null
            && (e.Source as Visual)?.FindAncestorOfType<TreeViewItem>(includeSelf: true)?.DataContext is NodeViewModel { IsHost: false } node)
        {
            Tree.SelectedItem = node;
        }
    }

    private static bool OnHostRow(object? source) =>
        (source as Visual)?.FindAncestorOfType<TreeViewItem>(includeSelf: true)?.DataContext is NodeViewModel { IsHost: true };

    private static void KeepOpen(object? sender, RoutedEventArgs e)
    {
        if (e.Source is TreeViewItem { DataContext: NodeViewModel node } item && !node.CanExpand)
        {
            item.SetCurrentValue(TreeViewItem.IsExpandedProperty, true);
        }
    }

    // The context menu key (or a right-click) on a tree item opens the mark of its line, the same as clicking its "+".
    private void OpenCableMark(object? sender, ContextRequestedEventArgs e) => e.Handled = ShowCableMark(e.Source);

    // Enter on the selected tree item does the same when its line can be marked: the "+" buttons are not in the Tab
    // order of the tree. Items without a markable line keep Enter for expanding and collapsing.
    private void OpenCableMarkByKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && e.KeyModifiers == KeyModifiers.None)
        {
            e.Handled = ShowCableMark(e.Source);
        }
    }

    // A click on a line's mark badge opens the same menu as its "+".
    // Left button only: a right-click opens it through ContextRequested, once.
    private void OpenCableMarkByBadge(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(null).Properties.IsLeftButtonPressed)
        {
            e.Handled = ShowCableMark(e.Source);
        }
    }

    private static bool ShowCableMark(object? source)
    {
        var item = (source as Visual)?.FindAncestorOfType<TreeViewItem>(includeSelf: true);
        if (item?.DataContext is NodeViewModel { CanMark: true } node
            && item.GetVisualDescendants().OfType<Button>().FirstOrDefault(button => button.Name == "CableMark" && button.DataContext == node) is { } plus)
        {
            plus.Flyout?.ShowAt(plus);
            return true;
        }
        return false;
    }
}
