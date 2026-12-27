using SkiaSharp;
using UsbHelper.App.Resources;

namespace UsbHelper.App.Settings;

/// <summary>
/// The user's own app icon: a copy drawn from their SVG, PNG or WebP as a square PNG, kept only on this computer and in
/// no export. Only that drawn copy is stored, never the file itself.
/// </summary>
public sealed class OwnIcon(string folder)
{
    public const long MaxBytes = 10 * 1024 * 1024;

    private const int Size = 512;

    public string Path { get; } = System.IO.Path.Combine(folder, "icon.png");

    /// <summary>The stored PNG, or null when there is none or it cannot be read.</summary>
    public byte[]? Read()
    {
        try
        {
            return File.Exists(Path) ? File.ReadAllBytes(Path) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Stores <paramref name="source"/> whole and centred on a transparent square; the old picture stays if this fails.</summary>
    /// <exception cref="InvalidDataException">Too large, or not a picture that can be read; the message says why.</exception>
    /// <exception cref="IOException">The file could not be read or written.</exception>
    /// <exception cref="UnauthorizedAccessException">The folder is not writable.</exception>
    public void Import(string source)
    {
        if (new FileInfo(source).Length > MaxBytes)
        {
            throw new InvalidDataException(Strings.IconTooLarge);
        }
        CompanyLogo.Drawing drawing;
        try
        {
            drawing = CompanyLogo.Drawing.Open(source);
        }
        catch (InvalidDataException e)
        {
            // The logo's words say "logo"; these say "icon".
            throw new InvalidDataException(e.Message == Strings.LogoTooLarge ? Strings.IconTooLarge : Strings.IconUnreadable, e);
        }
        using (drawing)
        {
            var width = (int)Math.Max(1, Math.Round(Size * Math.Min(1, drawing.Aspect)));
            var height = (int)Math.Max(1, Math.Round(Size * Math.Min(1, 1 / drawing.Aspect)));
            using var bitmap = new SKBitmap(new SKImageInfo(Size, Size, SKColorType.Rgba8888, SKAlphaType.Premul));
            using (var canvas = new SKCanvas(bitmap))
            {
                canvas.Clear(SKColors.Transparent);
                canvas.Translate((Size - width) / 2f, (Size - height) / 2f);
                drawing.DrawWhole(canvas, width, height);
            }
            using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
            Directory.CreateDirectory(folder);
            var temporary = Path + ".tmp";
            File.WriteAllBytes(temporary, png.ToArray());
            File.Move(temporary, Path, overwrite: true);
        }
    }

    /// <summary>Deletes the picture; none is fine.</summary>
    public void Remove()
    {
        if (File.Exists(Path))
        {
            File.Delete(Path);
        }
    }
}
