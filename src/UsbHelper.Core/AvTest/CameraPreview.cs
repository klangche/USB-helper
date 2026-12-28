namespace UsbHelper.Core.AvTest;

/// <summary>A small live picture from the camera (#885): 32-bit BGRA, one row after the other with no padding.</summary>
public sealed record CameraPreview(int Width, int Height, byte[] Bgra)
{
    /// <summary>The camera's rate and dropped frames just now (#922); null before there are enough frames.</summary>
    public CameraLive? Live { get; init; }

    /// <summary>The size the camera really sends, before shrinking; 0 when not told.</summary>
    public int CameraWidth { get; init; }

    public int CameraHeight { get; init; }

    /// <summary>The widest picture kept: a preview is for looking at, not for measuring.</summary>
    public const int MaxWidth = 480;

    /// <summary>
    /// Shrinks a BGRA picture by taking every n-th pixel and row, so n is the smallest whole number that brings the width
    /// to <see cref="MaxWidth"/> or less. <paramref name="rowBytes"/> is the source's row length, padding included.
    /// </summary>
    public static CameraPreview Shrink(ReadOnlySpan<byte> source, int width, int height, int rowBytes)
    {
        var step = Math.Max(1, (width + MaxWidth - 1) / MaxWidth);
        var outWidth = width / step;
        var outHeight = height / step;
        var picture = new byte[outWidth * outHeight * 4];
        for (var y = 0; y < outHeight; y++)
        {
            for (var x = 0; x < outWidth; x++)
            {
                source.Slice((y * step * rowBytes) + (x * step * 4), 4).CopyTo(picture.AsSpan(((y * outWidth) + x) * 4, 4));
            }
        }
        return new CameraPreview(outWidth, outHeight, picture);
    }
}
