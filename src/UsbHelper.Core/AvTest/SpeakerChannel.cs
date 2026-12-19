namespace UsbHelper.Core.AvTest;

/// <summary>Which speaker channel a sound plays on (#918).</summary>
public enum SpeakerChannel
{
    /// <summary>Left, then right, each for half of the sound; shows both channels work.</summary>
    LeftThenRight,
    Both,
    Left,
    Right,
}

/// <summary>How loud each channel is at a point in the sound.</summary>
public static class SpeakerChannels
{
    /// <summary>The gains (left, right) for <paramref name="channel"/> at <paramref name="position"/>, 0 at the start to 1 at the end of the sound.</summary>
    public static (float Left, float Right) Gains(SpeakerChannel channel, double position) => channel switch
    {
        SpeakerChannel.Left => (1, 0),
        SpeakerChannel.Right => (0, 1),
        SpeakerChannel.LeftThenRight => position < 0.5 ? (1, 0) : (0, 1),
        _ => (1, 1),
    };
}
