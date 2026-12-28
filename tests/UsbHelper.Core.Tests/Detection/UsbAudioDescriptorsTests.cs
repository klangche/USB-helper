using UsbHelper.Core.Detection;

namespace UsbHelper.Core.Tests.Detection;

public class UsbAudioDescriptorsTests
{
    private static byte[] Interface(int number, int setting, int cls, int subclass) => [9, 4, (byte)number, (byte)setting, 0, (byte)cls, (byte)subclass, 0, 0];

    private static byte[] Endpoint(int address, int attributes) => [9, 5, (byte)address, (byte)attributes, 0, 1, 1, 0, 0];

    private static byte[] Configuration(params byte[][] descriptors)
    {
        var body = descriptors.SelectMany(each => each).ToArray();
        var total = 9 + body.Length;
        return [9, 2, (byte)total, (byte)(total >> 8), 2, 1, 0, 0x80, 50, .. body];
    }

    [Fact]
    public void AnInputDataEndpointIsAMicrophone() => Assert.Equal(AudioDirections.Input,
        UsbAudioDescriptors.Directions(Configuration(Interface(1, 0, 1, 2), Interface(1, 1, 1, 2), Endpoint(0x81, 0x05))));

    // A speaker's feedback endpoint comes after the data endpoint and goes the other way: it is no microphone.
    [Fact]
    public void AFeedbackEndpointIsNotCounted() => Assert.Equal(AudioDirections.Output,
        UsbAudioDescriptors.Directions(Configuration(Interface(1, 1, 1, 2), Endpoint(0x01, 0x05), Endpoint(0x81, 0x11))));

    [Fact]
    public void AHeadsetHasBoth() => Assert.Equal(AudioDirections.Input | AudioDirections.Output, UsbAudioDescriptors.Directions(
        Configuration(Interface(1, 1, 1, 2), Endpoint(0x01, 0x09), Interface(2, 1, 1, 2), Endpoint(0x82, 0x0D))));

    // MIDI and a video stream say nothing about audio's direction.
    [Fact]
    public void OtherEndpointsSayNothing() => Assert.Null(UsbAudioDescriptors.Directions(
        Configuration(Interface(1, 0, 1, 3), Endpoint(0x81, 0x02), Interface(2, 1, 14, 2), Endpoint(0x82, 0x05))));

    [Fact]
    public void CutDescriptorsSayNothing()
    {
        var whole = Configuration(Interface(1, 1, 1, 2), Endpoint(0x81, 0x05));
        Assert.Null(UsbAudioDescriptors.Directions(whole.AsSpan(0, whole.Length - 1)));
        Assert.Null(UsbAudioDescriptors.Directions([]));
    }
}
