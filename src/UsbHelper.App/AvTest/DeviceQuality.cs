using System.Globalization;
using UsbHelper.App.Resources;
using UsbHelper.Core.AvTest;

namespace UsbHelper.App.AvTest;

/// <summary>
/// What a microphone, speaker or camera says it can do, and whether that is good enough for video conferencing: speech
/// needs 16 kHz (wideband) or more, a picture at least 1280×720 at 30 frames a second. Read from what the system lists,
/// not measured; the tests measure what really arrives.
/// </summary>
public static class DeviceQuality
{
    /// <summary>The lowest sample rate that carries wideband speech.</summary>
    public const double MinSpeechHz = 16000;

    public static string Audio(AudioDevice device)
    {
        var formats = device.Info.SupportedDataFormats;
        if (formats is not { Length: > 0 })
        {
            return Strings.TestsQualityNone;
        }
        var best = formats.Max(format => (double)format.SampleRate);
        var verdict = best >= MinSpeechHz ? Strings.TestsQualityGood : Strings.TestsQualityAudioPoor;
        return string.Format(CultureInfo.CurrentCulture, Strings.TestsQualityAudio, best / 1000, verdict);
    }

    public static string Camera(CameraDevice camera)
    {
        if (camera.Modes.Count == 0)
        {
            return Strings.TestsQualityNone;
        }
        var best = camera.Modes.OrderByDescending(mode => (long)mode.Width * mode.Height).First();
        var good = camera.Modes.Any(mode => mode.Width >= 1280 && mode.Height >= 720 && mode.MaxFps >= 30);
        var verdict = good ? Strings.TestsQualityGood : Strings.TestsQualityCameraPoor;
        return string.Format(CultureInfo.CurrentCulture, Strings.TestsQualityCamera, best.Width, best.Height, best.MaxFps, verdict);
    }
}
