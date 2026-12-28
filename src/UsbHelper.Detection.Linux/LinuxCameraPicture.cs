using UsbHelper.Core.AvTest;

namespace UsbHelper.Detection.Linux;

/// <summary>Makes the small preview picture from an uncompressed frame (YUY2, UYVY or NV12), taking every n-th pixel.</summary>
public static class LinuxCameraPicture
{
    /// <returns>Null for another format, or a frame too short for its size.</returns>
    public static CameraPreview? From(string format, byte[] frame, int length, int width, int height, int rowBytes)
    {
        var packed = format is "YUYV" or "UYVY";
        if ((!packed && format != "NV12") || width <= 0 || height <= 0 || rowBytes < width * (packed ? 2 : 1)
            // NV12 has half as much colour again after the brightness.
            || length < (long)rowBytes * (packed ? height : height + (height / 2)))
        {
            return null;
        }
        var step = Math.Max(1, (width + CameraPreview.MaxWidth - 1) / CameraPreview.MaxWidth);
        var (outWidth, outHeight) = (width / step, height / step);
        var picture = new byte[outWidth * outHeight * 4];
        for (var y = 0; y < outHeight; y++)
        {
            for (var x = 0; x < outWidth; x++)
            {
                var (sx, sy) = (x * step, y * step);
                int luma, u, v;
                if (packed)
                {
                    // Two pixels in four bytes: Y U Y V, or U Y V Y.
                    var pair = (sy * rowBytes) + ((sx & ~1) * 2);
                    var first = format == "YUYV" ? 0 : 1;
                    luma = frame[(sy * rowBytes) + (sx * 2) + first];
                    u = frame[pair + 1 - first];
                    v = frame[pair + 3 - first];
                }
                else
                {
                    // A full plane of brightness, then one U and V pair for every 2 by 2 pixels.
                    var chroma = (height * rowBytes) + (sy / 2 * rowBytes) + (sx & ~1);
                    luma = frame[(sy * rowBytes) + sx];
                    u = frame[chroma];
                    v = frame[chroma + 1];
                }
                // BT.601 video range to BGRA.
                var (c, d, e) = (298 * (luma - 16), u - 128, v - 128);
                var at = ((y * outWidth) + x) * 4;
                picture[at] = Clamp((c + (516 * d) + 128) >> 8);
                picture[at + 1] = Clamp((c - (100 * d) - (208 * e) + 128) >> 8);
                picture[at + 2] = Clamp((c + (409 * e) + 128) >> 8);
                picture[at + 3] = 255;
            }
        }
        return new CameraPreview(outWidth, outHeight, picture);
    }

    private static byte Clamp(int value) => (byte)Math.Clamp(value, 0, 255);
}
