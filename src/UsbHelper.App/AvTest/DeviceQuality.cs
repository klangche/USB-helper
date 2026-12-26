using System.Globalization;
using UsbHelper.App.Resources;
using UsbHelper.Core.AvTest;

namespace UsbHelper.App.AvTest;

/// <summary>
/// What a microphone, speaker or camera says it can do, and what that format is enough for: video conferencing (16 kHz,
/// 1280×720 at 30), broadcast (48 kHz, 1920×1080 at 30) or studio recording (96 kHz, 3840×2160 at 30). Read from what the system lists,
/// not measured; the tests measure what really arrives.
/// </summary>
public static class DeviceQuality
{
    /// <summary>The lowest sample rate that carries wideband speech.</summary>
    public const double MinSpeechHz = 16000;

    /// <summary>The usual sample rate of broadcast sound.</summary>
    public const double BroadcastHz = 48000;

    /// <summary>A sample rate used for studio recording.</summary>
    public const double StudioHz = 96000;

    public static string Audio(AudioDevice device)
    {
        var formats = device.Info.SupportedDataFormats;
        if (formats is not { Length: > 0 })
        {
            return Strings.TestsQualityNone;
        }
        var best = formats.Max(format => (double)format.SampleRate);
        var verdict = best >= StudioHz ? Strings.TestsQualityAudioStudio
            : best >= BroadcastHz ? Strings.TestsQualityAudioBroadcast
            : best >= MinSpeechHz ? Strings.TestsQualityAudioGood
            : Strings.TestsQualityAudioPoor;
        return string.Format(CultureInfo.CurrentCulture, Strings.TestsQualityAudio, best / 1000, verdict);
    }

    public static string Camera(CameraDevice camera)
    {
        if (camera.Modes.Count == 0)
        {
            return Strings.TestsQualityNone;
        }
        var best = camera.Modes.OrderByDescending(mode => (long)mode.Width * mode.Height).First();
        bool Has(int width, int height) => camera.Modes.Any(mode => mode.Width >= width && mode.Height >= height && mode.MaxFps >= 30);
        var verdict = Has(3840, 2160) ? Strings.TestsQualityCameraStudio
            : Has(1920, 1080) ? Strings.TestsQualityCameraBroadcast
            : Has(1280, 720) ? Strings.TestsQualityCameraGood
            : Strings.TestsQualityCameraPoor;
        return string.Format(CultureInfo.CurrentCulture, Strings.TestsQualityCamera, best.Width, best.Height, best.MaxFps, verdict);
    }
}
