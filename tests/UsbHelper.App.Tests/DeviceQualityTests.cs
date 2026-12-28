using UsbHelper.App.AvTest;
using UsbHelper.Core.AvTest;
using UsbHelper.Core.Database;

namespace UsbHelper.App.Tests;

public class DeviceQualityTests
{
    private static readonly QualityLevels Levels = new(
        [new("big", 3840, 2160, 30), new("small", 1280, 720, 30), new("below")],
        [new("good", Hz: 16000), new("poor")]);

    [Theory]
    [InlineData(3840, 2160, "big")]
    [InlineData(1920, 1080, "small")]
    [InlineData(640, 480, "below")]
    public void A_camera_gets_the_first_level_it_meets(int width, int height, string says) =>
        Assert.EndsWith($"fps. {says}", DeviceQuality.Camera(new CameraDevice("Cam", [new CameraMode(width, height, 30)]), Levels));

    [Fact]
    public void A_camera_at_29_97_fps_counts_as_30() =>
        Assert.EndsWith("big", DeviceQuality.Camera(new CameraDevice("Cam", [new CameraMode(3840, 2160, 29.97)]), Levels));

    [Fact]
    public void The_note_follows_the_camera_level() =>
        Assert.EndsWith("big note", DeviceQuality.Camera(new CameraDevice("Cam", [new CameraMode(3840, 2160, 30)]), Levels with { CameraNote = "note" }));

    [Fact]
    public void A_database_without_levels_shows_only_the_format()
    {
        var camera = new CameraDevice("Cam", [new CameraMode(1920, 1080, 30)]);
        Assert.Equal("Up to 1920×1080 at 30 fps.", DeviceQuality.Camera(camera, QualityLevels.None));
    }

    [Fact]
    public void A_camera_with_no_modes_says_nothing_is_reported()
    {
        Assert.Contains("not reported", DeviceQuality.Camera(new CameraDevice("Cam", []), Levels));
    }
}
