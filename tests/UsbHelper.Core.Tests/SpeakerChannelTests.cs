using UsbHelper.Core.AvTest;

namespace UsbHelper.Core.Tests;

public class SpeakerChannelTests
{
    [Theory]
    [InlineData(SpeakerChannel.Both, 0.2, 1, 1)]
    [InlineData(SpeakerChannel.Left, 0.9, 1, 0)]
    [InlineData(SpeakerChannel.Right, 0.1, 0, 1)]
    [InlineData(SpeakerChannel.LeftThenRight, 0.25, 1, 0)]
    [InlineData(SpeakerChannel.LeftThenRight, 0.75, 0, 1)]
    public void Each_channel_gets_its_gain(SpeakerChannel channel, double position, float left, float right) =>
        Assert.Equal((left, right), SpeakerChannels.Gains(channel, position));
}
