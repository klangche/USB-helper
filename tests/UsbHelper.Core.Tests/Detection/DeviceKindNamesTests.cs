using UsbHelper.Core.Detection;

namespace UsbHelper.Core.Tests.Detection;

public class DeviceKindNamesTests
{
    [Theory]
    [InlineData(UsbDeviceKind.Camera, null, null, "camera")]
    [InlineData(UsbDeviceKind.Audio, AudioDirections.Input, null, "audio,microphone")]
    [InlineData(UsbDeviceKind.Audio, AudioDirections.Output, null, "audio,speaker")]
    [InlineData(UsbDeviceKind.Audio, null, null, "audio")] // No direction said: never guessed.
    [InlineData(UsbDeviceKind.CameraAndAudio, AudioDirections.Input, null, "camera,audio,microphone")]
    [InlineData(UsbDeviceKind.Neither, null, true, "hid")]
    [InlineData(UsbDeviceKind.Neither, null, null, "")]
    public void AreWhatTheSystemSays(UsbDeviceKind kind, AudioDirections? audio, bool? hidOnly, string names) =>
        Assert.Equal(names, string.Join(',', UsbDeviceKinds.Names(kind, audio, hidOnly)));

    [Fact]
    public void OnlyADeviceWithNothingButHidIsHid()
    {
        Assert.True(UsbDeviceKinds.HidOnly([3, 3]));
        Assert.Null(UsbDeviceKinds.HidOnly([1, 3])); // A headset with buttons.
        Assert.Null(UsbDeviceKinds.HidOnly([]));
        Assert.Null(UsbDeviceKinds.HidOnly(null));
    }
}
