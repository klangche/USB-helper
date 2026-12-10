using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using SkiaSharp;
using UsbHelper.App.Overview;

namespace UsbHelper.App;

/// <summary>
/// The visual overview (#694, #735): the USB tree by tier in one of four layouts, redrawn at the window's size, always with room
/// for seven tiers so every tree is drawn at one scale. A click beside it closes it.
/// </summary>
public partial class OverviewWindow : InAppDialog
{
    private readonly OverviewNode? root;
    private OverviewLayoutKind layout;
    private bool redrawPosted;
    private bool closed;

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
                PostRedraw();
            }
        };
        Closed += (_, _) =>
        {
            closed = true; // A redraw already posted draws nothing now.
            (Drawing.Source as IDisposable)?.Dispose();
        };
    }

    private void LayoutClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { Name: { } name } && Enum.TryParse<OverviewLayoutKind>(name, out var chosen))
        {
            layout = chosen;
        }
        Checked();
        PostRedraw();
    }

    // Only the layout shown is pressed in.
    private void Checked()
    {
        foreach (var button in new ToggleButton[] { Circles, LeftToRight, TopToBottom, Pyramid })
        {
            button.IsChecked = button.Name == layout.ToString();
        }
    }

    // Once per burst of size changes, after layout: a live resize draws once a frame at most.
    private void PostRedraw()
    {
        if (!redrawPosted)
        {
            redrawPosted = true;
            Dispatcher.UIThread.Post(Redraw, DispatcherPriority.Background);
        }
    }

    // Drawn straight into the bitmap's pixels at the screen's scale: the window's space for up to seven tiers, longer along
    // the tiers for a deeper tree, which then scrolls.
    private void Redraw()
    {
        redrawPosted = false;
        var viewport = Canvas.Bounds.Size;
        if (root == null || closed || viewport.Width < 10 || viewport.Height < 10)
        {
            return;
        }
        var drawn = OverviewDrawing.CanvasSize(root, layout, new SKSize((float)viewport.Width, (float)viewport.Height));
        var size = new Size(drawn.Width, drawn.Height);
        var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        var pixels = new PixelSize((int)Math.Ceiling(size.Width * scale), (int)Math.Ceiling(size.Height * scale));
        var bitmap = new WriteableBitmap(pixels, new Vector(96 * scale, 96 * scale), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using (var buffer = bitmap.Lock())
        {
            var info = new SKImageInfo(pixels.Width, pixels.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var surface = SKSurface.Create(info, buffer.Address, buffer.RowBytes);
            surface.Canvas.Scale((float)scale);
            OverviewDrawing.Draw(surface.Canvas, root, layout, SKRect.Create((float)size.Width, (float)size.Height));
        }
        var old = Drawing.Source as IDisposable;
        Drawing.Width = size.Width;
        Drawing.Height = size.Height;
        Drawing.Source = bitmap;
        old?.Dispose();
    }
}
