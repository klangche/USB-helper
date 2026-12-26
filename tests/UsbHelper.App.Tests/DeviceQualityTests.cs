using UsbHelper.App.AvTest;
using UsbHelper.Core.AvTest;

namespace UsbHelper.App.Tests;

public class DeviceQualityTests
{
    [Fact]
    public void A_camera_with_720p_at_30_fps_is_good_for_video_conferencing()
    {
        var camera = new CameraDevice("Cam", [new CameraMode(1920, 1080, 30), new CameraMode(640, 480, 30)]);
        Assert.Contains("Up to 1920×1080 at 30 fps.", DeviceQuality.Camera(camera));
        Assert.Contains("Full HD broadcast", DeviceQuality.Camera(camera));
    }

    [Theory]
    [InlineData(1280, 720, "720p picture")]
    [InlineData(1552, 1552, "720p picture")]
    [InlineData(3840, 2160, "4K studio recording")]
    public void A_camera_is_rated_by_the_largest_picture_it_has_at_30_fps(int width, int height, string says) =>
        Assert.Contains(says, DeviceQuality.Camera(new CameraDevice("Cam", [new CameraMode(width, height, 30)])));

    [Fact]
    public void A_camera_below_720p_is_weak()
    {
        var camera = new CameraDevice("Cam", [new CameraMode(640, 480, 30)]);
        Assert.Contains("Weak for video conferencing", DeviceQuality.Camera(camera));
    }

    [Fact]
    public void A_camera_with_no_modes_says_nothing_is_reported()
    {
        Assert.Contains("not reported", DeviceQuality.Camera(new CameraDevice("Cam", [])));
    }
}
