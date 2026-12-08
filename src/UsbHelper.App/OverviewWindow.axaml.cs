using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using UsbHelper.App.Overview;

namespace UsbHelper.App;

/// <summary>The visual overview (#694): the USB tree by tier in one of four layouts, redrawn at the window's size.</summary>
public partial class OverviewWindow : InAppDialog
{
    private readonly OverviewNode? root;
    private OverviewLayoutKind layout;

    public OverviewWindow()
    {
        InitializeComponent();
    }

    public OverviewWindow(OverviewNode root, OverviewLayoutKind layout) : this()
    {
        this.root = root;
        this.layout = layout;
        Checked();
        Canvas.PropertyChanged += (_, e) =>
        {
            if (e.Property == BoundsProperty)
            {
                Redraw();
            }
        };
    }

    /// <summary>The layout shown, as the buttons choose it.</summary>
    public OverviewLayoutKind Layout => layout;

    private void LayoutClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { Name: { } name } && Enum.TryParse<OverviewLayoutKind>(name, out var chosen))
        {
            layout = chosen;
        }
        Checked();
        Redraw();
    }

    // Only the layout shown is pressed in.
    private void Checked()
    {
        foreach (var button in new ToggleButton[] { Circles, LeftToRight, TopToBottom, Pyramid })
        {
            button.IsChecked = button.Name == layout.ToString();
        }
    }

    private void Redraw()
    {
        var size = Canvas.Bounds.Size;
        if (root == null || size.Width < 10 || size.Height < 10)
        {
            return;
        }
        var scale = (float)(TopLevel.GetTopLevel(this)?.RenderScaling ?? 1);
        var png = OverviewDrawing.Png(root, layout, (float)size.Width, (float)size.Height, scale);
        var old = Drawing.Source as IDisposable;
        Drawing.Source = new Bitmap(new MemoryStream(png));
        old?.Dispose();
    }
}
