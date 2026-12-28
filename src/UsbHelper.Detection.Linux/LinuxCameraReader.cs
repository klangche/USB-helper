using System.Text;
using UsbHelper.Core.AvTest;

namespace UsbHelper.Detection.Linux;

/// <summary>
/// Lists the cameras in <c>/dev/video*</c> with the sizes and frame rates their drivers list. Linux answers these
/// questions only on an open node, but nothing is captured, so no camera light comes on. A node that cannot be opened
/// (no permission) or is no camera is left out.
/// </summary>
public static class LinuxCameraReader
{
    internal sealed record Offer(uint Format, int Width, int Height, uint Numerator, uint Denominator)
    {
        public double Fps => Numerator == 0 ? 0 : (double)Denominator / Numerator;
    }

    public static IReadOnlyList<CameraDevice> Read()
    {
        var cameras = new List<CameraDevice>();
        var nodes = Directory.Exists("/dev") ? Directory.GetFiles("/dev", "video*") : [];
        foreach (var path in nodes.OrderBy(path => path.Length).ThenBy(path => path, StringComparer.Ordinal))
        {
            using var device = V4l2.Open(path, out _);
            if (device != null && Describe(device, path) is { } camera)
            {
                cameras.Add(camera);
            }
        }
        return cameras;
    }

    internal static CameraDevice? Describe(IV4l2Device device, string path)
    {
        var capability = new byte[104];
        if (device.Ioctl(V4l2.QueryCap, capability) != 0)
        {
            return null;
        }
        var all = V4l2.U32(capability, 84);
        var own = (all & V4l2.DeviceCapsGiven) != 0 ? V4l2.U32(capability, 88) : all;
        const uint needed = V4l2.CaptureCapability | V4l2.StreamingCapability;
        if ((own & needed) != needed)
        {
            return null;
        }
        var card = capability.AsSpan(16, 32);
        var end = card.IndexOf((byte)0);
        var name = Name(Encoding.UTF8.GetString(end < 0 ? card : card[..end]));
        var offers = Offers(device);
        return offers.Count == 0 || name.Length == 0
            ? null
            : new CameraDevice(name, // The Linux meter always opens the fastest offer of a size, so that is the one rate offered.
                [.. CameraDevice.Summarize(offers.Where(offer => offer.Fps > 0).Select(offer => new CameraMode(offer.Width, offer.Height, offer.Fps))).Select(mode => mode with { Rates = [mode.MaxFps] })], path);
    }

    // The USB camera driver often says the name twice, the second cut off: "Integrated Camera: Integrated C".
    internal static string Name(string card)
    {
        var colon = card.IndexOf(": ", StringComparison.Ordinal);
        return colon > 0 && card[..colon].StartsWith(card[(colon + 2)..], StringComparison.Ordinal) ? card[..colon] : card;
    }

    /// <summary>Every format, size and highest frame rate the driver lists.</summary>
    internal static IReadOnlyList<Offer> Offers(IV4l2Device device)
    {
        const uint capture = 1, discrete = 1;
        var offers = new List<Offer>();
        for (uint index = 0; index < 64; index++)
        {
            var format = V4l2.Data(64, (0, index), (4, capture));
            if (device.Ioctl(V4l2.EnumFmt, format) != 0)
            {
                break;
            }
            var code = V4l2.U32(format, 44);
            for (uint size = 0; size < 256; size++)
            {
                var frame = V4l2.Data(44, (0, size), (4, code));
                if (device.Ioctl(V4l2.EnumFrameSizes, frame) != 0)
                {
                    break;
                }
                if (V4l2.U32(frame, 8) == discrete)
                {
                    offers.Add(Fastest(device, code, (int)V4l2.U32(frame, 12), (int)V4l2.U32(frame, 16)));
                    continue;
                }
                // A range of sizes: the standard ones inside it, and the biggest.
                uint minWidth = V4l2.U32(frame, 12), maxWidth = V4l2.U32(frame, 16), stepWidth = Math.Max(1, V4l2.U32(frame, 20));
                uint minHeight = V4l2.U32(frame, 24), maxHeight = V4l2.U32(frame, 28), stepHeight = Math.Max(1, V4l2.U32(frame, 32));
                foreach (var (width, height) in CameraDevice.StandardSizes.Append(((int)maxWidth, (int)maxHeight)).Distinct())
                {
                    if (width >= minWidth && width <= maxWidth && (width - minWidth) % stepWidth == 0
                        && height >= minHeight && height <= maxHeight && (height - minHeight) % stepHeight == 0)
                    {
                        offers.Add(Fastest(device, code, width, height));
                    }
                }
                break;
            }
        }
        return offers;
    }

    // The shortest frame interval listed for this size; for a range, its minimum.
    private static Offer Fastest(IV4l2Device device, uint format, int width, int height)
    {
        var best = new Offer(format, width, height, 0, 0);
        for (uint index = 0; index < 64; index++)
        {
            var interval = V4l2.Data(52, (0, index), (4, format), (8, (uint)width), (12, (uint)height));
            if (device.Ioctl(V4l2.EnumFrameIntervals, interval) != 0)
            {
                break;
            }
            var found = best with { Numerator = V4l2.U32(interval, 20), Denominator = V4l2.U32(interval, 24) };
            if (found.Fps > best.Fps)
            {
                best = found;
            }
            if (V4l2.U32(interval, 16) != 1)
            {
                break;
            }
        }
        return best;
    }
}
