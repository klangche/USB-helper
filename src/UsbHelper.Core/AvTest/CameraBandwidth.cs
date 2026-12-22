using UsbHelper.Core.Detection;

namespace UsbHelper.Core.AvTest;

/// <summary>What a camera's picture format asks of the USB link (#922). Facts for the reader, never a rating.</summary>
/// <param name="Format">The wire format as the camera reports it, normalised: YUY2, NV12, MJPEG, H264 and so on.</param>
/// <param name="Compressed">The camera compresses the picture itself; its data rate depends on the scene and is not computed.</param>
/// <param name="RequiredMbps">What the raw picture needs at this size and rate, in megabit per second; null when compressed or unknown.</param>
/// <param name="LinkMbps">The link's raw speed in megabit per second; null when the link speed is not known.</param>
public sealed record CameraBandwidth(string Format, bool Compressed, double? RequiredMbps, double? LinkMbps)
{
    /// <summary>Streaming (isochronous) traffic may take at most this share of a USB 2 link; the rest is kept for others.</summary>
    public const double Usb2StreamShare = 0.8;

    /// <summary>True when the raw picture cannot fit the link at all; null when not known.</summary>
    public bool? TooBig => SentUncompressed && RequiredMbps is { } need && LinkMbps is { } link ? need > link * Share(link) : null;

    /// <summary>
    /// True when the format also is what the cable carries. The operating system may decode a camera's compressed stream
    /// into NV12 or RGB before the app sees it, so only YUY2 and UYVY are taken to be sent as they arrive.
    /// </summary>
    public bool SentUncompressed => Format is "YUY2" or "UYVY";

    private static double Share(double link) => link <= 480 ? Usb2StreamShare : 1;

    /// <summary>The raw speed of <paramref name="speed"/> in megabit per second.</summary>
    public static double Mbps(UsbLinkSpeed speed) => speed switch
    {
        UsbLinkSpeed.Low => 1.5,
        UsbLinkSpeed.Full => 12,
        UsbLinkSpeed.High => 480,
        UsbLinkSpeed.Super => 5000,
        _ => 10000,
    };

    /// <summary>Works out what <paramref name="format"/> asks at <paramref name="width"/> × <paramref name="height"/> and <paramref name="fps"/>.</summary>
    public static CameraBandwidth Of(string? format, int width, int height, double fps, UsbLinkSpeed? link)
    {
        var name = Normalize(format);
        var linkMbps = link is { } speed ? Mbps(speed) : (double?)null;
        if (name == "")
        {
            return new CameraBandwidth("", false, null, linkMbps);
        }
        if (IsCompressed(name))
        {
            return new CameraBandwidth(name, true, null, linkMbps);
        }
        var bits = BitsPerPixel(name);
        return new CameraBandwidth(name, false, bits == 0 || width <= 0 || height <= 0 || fps <= 0 ? null : width * (double)height * bits * fps / 1e6, linkMbps);
    }

    /// <summary>The usual name of a format code: the macOS four-letter codes and the Windows names both end up as one of these.</summary>
    public static string Normalize(string? format) => (format ?? "").Trim().ToUpperInvariant() switch
    {
        "YUY2" or "YUYV" or "YUVS" => "YUY2",
        "UYVY" or "2VUY" => "UYVY",
        "NV12" or "420V" or "420F" => "NV12",
        "I420" or "YV12" => "I420",
        "MJPG" or "MJPEG" or "DMB1" or "JPEG" => "MJPEG",
        "H264" or "AVC1" or "X264" => "H264",
        "HEVC" or "HVC1" or "H265" => "HEVC",
        "RGB24" => "RGB24",
        "RGB32" or "BGRA" or "ARGB" => "RGB32",
        var other => other,
    };

    private static bool IsCompressed(string name) => name is "MJPEG" or "H264" or "HEVC";

    private static int BitsPerPixel(string name) => name switch
    {
        "YUY2" or "UYVY" => 16,
        "NV12" or "I420" => 12,
        "RGB24" => 24,
        "RGB32" => 32,
        _ => 0,
    };

    /// <summary>A macOS four-character code as text, for example 0x32767579 as "2vuy".</summary>
    public static string FourCc(uint code) => code == 0
        ? ""
        : new string([(char)(code >> 24 & 0xFF), (char)(code >> 16 & 0xFF), (char)(code >> 8 & 0xFF), (char)(code & 0xFF)]).Trim('\0', ' ');
}
