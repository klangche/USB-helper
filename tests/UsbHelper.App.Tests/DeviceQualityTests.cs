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
        Assert.Contains("Good for video conferencing", DeviceQuality.Camera(camera));
    }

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
