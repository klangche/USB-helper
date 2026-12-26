using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using SkiaSharp;

namespace UsbHelper.App;

/// <summary>
/// One still, soft picture of a page, for behind a dialog or a popup in the new design. Made once, at a quarter of the size:
/// a live blur is drawn again with every frame of the aliveness strip and cost a whole processor core in software rendering.
/// </summary>
internal static class Backdrop
{
    private const double Scale = 0.25;

    public static Bitmap? Of(Control page)
    {
        var size = new PixelSize((int)(page.Bounds.Width * Scale), (int)(page.Bounds.Height * Scale));
        if (size.Width < 1 || size.Height < 1)
        {
            return null;
        }
        using var sharp = new RenderTargetBitmap(size, new Vector(96 * Scale, 96 * Scale));
        using (Shadows.LeaveOut(page)) // The picture is drawn at another scale.
        {
            sharp.Render(page);
        }
        using var png = new MemoryStream();
        sharp.Save(png, new PngBitmapEncoderOptions());
        if (png.Length == 0) // Nothing was drawn (headless tests): no picture, only the layer.
        {
            return null;
        }
        using var source = SKBitmap.Decode(png.ToArray());
        using var soft = new SKBitmap(source.Width, source.Height);
        using (var canvas = new SKCanvas(soft))
        using (var paint = new SKPaint { ImageFilter = SKImageFilter.CreateBlur(1.5f, 1.5f, SKShaderTileMode.Clamp) })
        {
            canvas.DrawBitmap(source, 0, 0, SKSamplingOptions.Default, paint);
        }
        using var data = soft.Encode(SKEncodedImageFormat.Png, 100);
        using var result = new MemoryStream(data.ToArray());
        return new Bitmap(result);
    }
}
