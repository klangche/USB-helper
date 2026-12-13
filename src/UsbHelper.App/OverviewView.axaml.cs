using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using SkiaSharp;
using UsbHelper.App.Overview;

namespace UsbHelper.App;

/// <summary>
/// The visual overview (#694) in the main window's place when the switch is on Overview (#755): the USB tree by tier in
/// one of three layouts, redrawn at the view's size and whenever the theme changes, always seven tiers so every tree is
/// drawn at one scale; deeper boxes go in the "Tier 7+" death zone (#735). Its colours are the theme's, so it follows
/// light and dark mode and the design switch.
/// </summary>
public partial class OverviewView : UserControl
{
    private OverviewNode? root;
    private OverviewLayoutKind layout;
    private bool redrawPosted;
    private bool started;

    public OverviewView()
    {
        InitializeComponent();
        Canvas.PropertyChanged += (_, e) =>
        {
            if (e.Property == BoundsProperty)
            {
                PostRedraw();
            }
        };
        ActualThemeVariantChanged += (_, _) => PostRedraw();
        // #756: choosing another theme swaps a Styles file of the application, which is no theme variant change.
        void ThemeSwapped(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e) => PostRedraw();
        DetachedFromVisualTree += (_, _) =>
        {
            (Drawing.Source as IDisposable)?.Dispose();
            Drawing.Source = null;
            if (Application.Current is { } detached)
            {
                detached.Styles.CollectionChanged -= ThemeSwapped;
            }
        };
        AttachedToVisualTree += (_, _) =>
        {
            if (Application.Current is { } attached)
            {
                attached.Styles.CollectionChanged += ThemeSwapped;
            }
            PostRedraw();
        };
    }

    /// <summary>Shows <paramref name="root"/>; the first time in <paramref name="kind"/>, the layout the settings pick, after that in the one the buttons here chose.</summary>
    public void Show(OverviewNode root, OverviewLayoutKind kind)
    {
        this.root = root;
        if (!started)
        {
            layout = kind;
            started = true;
        }
        var warnings = root.All().SelectMany(node => node.Warnings.Select(warning => $"⚠ {node.Name}: {warning}")).ToList();
        Warnings.ItemsSource = warnings;
        WarningsBox.IsVisible = warnings.Count > 0;
        Checked();
        PostRedraw();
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
        foreach (var button in new ToggleButton[] { Circles, LeftToRight, TopToBottom })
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

    // The surface, the text and the accent of the theme in use, as the drawing's palette (#755). The surface is the app's
    // named colour AppSurface (#756), which a theme overrides, else the system's page background.
    private OverviewPalette Palette()
    {
        SKColor? Of(string key) =>
            this.TryFindResource(key, ActualThemeVariant, out var value)
                ? value switch { ISolidColorBrush brush => new SKColor(brush.Color.R, brush.Color.G, brush.Color.B), Color color => new SKColor(color.R, color.G, color.B), _ => null }
                : null;
        var dark = ActualThemeVariant == Avalonia.Styling.ThemeVariant.Dark;
        return OverviewPalette.FromTheme(
            Of("AppSurface") ?? Of("SystemControlPageBackgroundAltHighBrush") ?? (dark ? SKColors.Black : SKColors.White),
            Of("SystemControlForegroundBaseHighBrush") ?? (dark ? SKColors.White : SKColors.Black),
            Of("SystemAccentColor") ?? OverviewPalette.Light.Accent);
    }

    // Drawn straight into the bitmap's pixels at the screen's scale. The bitmap stays at 96 dpi, so its size is its pixels and
    // the image scales it into the canvas: one tagged with the screen's dpi showed only its top left corner on a scaled screen.
    private void Redraw()
    {
        redrawPosted = false;
        var size = Canvas.Bounds.Size;
        if (root == null || !IsVisible || size.Width < 10 || size.Height < 10)
        {
            return;
        }
        var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        var pixels = new PixelSize((int)Math.Ceiling(size.Width * scale), (int)Math.Ceiling(size.Height * scale));
        var bitmap = new WriteableBitmap(pixels, new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using (var buffer = bitmap.Lock())
        {
            var info = new SKImageInfo(pixels.Width, pixels.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var surface = SKSurface.Create(info, buffer.Address, buffer.RowBytes);
            surface.Canvas.Scale((float)scale);
            OverviewDrawing.Draw(surface.Canvas, root, layout, SKRect.Create((float)size.Width, (float)size.Height), colours: Palette());
        }
        var old = Drawing.Source as IDisposable;
        Drawing.Source = bitmap;
        old?.Dispose();
    }
}
