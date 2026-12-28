using System.Globalization;
using UsbHelper.App.Resources;
using UsbHelper.Core.AvTest;
using UsbHelper.Core.Database;

namespace UsbHelper.App.AvTest;

/// <summary>
/// What a microphone, speaker or camera says it can do, and the words the database has for that level
/// (<see cref="QualityLevels"/>). Read from what the system lists, not measured; the tests measure what really arrives.
/// </summary>
public static class DeviceQuality
{
    /// <summary>The levels of the database in use.</summary>
    public static QualityLevels Levels { get; set; } = QualityLevels.None;

    public static string Audio(AudioDevice device, QualityLevels? levels = null)
    {
        var formats = device.Info.SupportedDataFormats;
        if (formats is not { Length: > 0 })
        {
            return Strings.TestsQualityNone;
        }
        var best = formats.Max(format => (double)format.SampleRate);
        var verdict = (levels ?? Levels).Audio.FirstOrDefault(level => best >= level.Hz)?.Text ?? "";
        return string.Format(CultureInfo.CurrentCulture, Strings.TestsQualityAudio, best / 1000, verdict).TrimEnd();
    }

    public static string Camera(CameraDevice camera, QualityLevels? levels = null)
    {
        if (camera.Modes.Count == 0)
        {
            return Strings.TestsQualityNone;
        }
        var best = camera.Modes.OrderByDescending(mode => (long)mode.Width * mode.Height).First();
        // Half a frame of slack: cameras report 29.97 and 59.94.
        var words = levels ?? Levels;
        var verdict = words.Camera.FirstOrDefault(level =>
            camera.Modes.Any(mode => mode.Width >= level.Width && mode.Height >= level.Height && mode.MaxFps >= level.Fps - 0.5))?.Text ?? "";
        return string.Format(CultureInfo.CurrentCulture, Strings.TestsQualityCamera, best.Width, best.Height, best.MaxFps, verdict).TrimEnd()
            + (words.CameraNote.Length > 0 ? " " + words.CameraNote : "");
    }
}
