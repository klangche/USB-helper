namespace UsbHelper.Core.Detection;

/// <summary>Which way a USB audio device's sound goes, as its own descriptors say: input is a microphone or line in.</summary>
[Flags]
public enum AudioDirections
{
    None = 0,
    Input = 1,
    Output = 2,
}

public static class UsbAudioDescriptors
{
    private const byte ConfigurationType = 2;
    private const byte InterfaceType = 4;
    private const byte EndpointType = 5;
    private const int AudioStreaming = 2;

    /// <summary>
    /// The directions from a configuration descriptor (USB 2.0 specification 9.6). Only AudioStreaming interfaces count,
    /// and in each alternate setting only the first isochronous endpoint: the USB Audio class puts the data endpoint
    /// first, and a feedback or synch endpoint, which goes the other way, after it. Null when the bytes are not a
    /// well-formed configuration descriptor or name no direction (MIDI only, for one): never a guess.
    /// </summary>
    public static AudioDirections? Directions(ReadOnlySpan<byte> configuration)
    {
        if (configuration.Length < 4 || configuration[1] != ConfigurationType)
        {
            return null;
        }
        var total = configuration[2] | (configuration[3] << 8);
        if (total > configuration.Length)
        {
            return null;
        }
        var directions = AudioDirections.None;
        var streaming = false;
        for (var offset = 0; offset < total;)
        {
            var length = configuration[offset];
            if (length < 2 || offset + length > total)
            {
                return null;
            }
            var type = configuration[offset + 1];
            if (type == InterfaceType && length >= 9)
            {
                streaming = configuration[offset + 5] == UsbDeviceKinds.AudioClass && configuration[offset + 6] == AudioStreaming;
            }
            else if (type == EndpointType && length >= 7 && streaming && (configuration[offset + 3] & 3) == 1)
            {
                directions |= (configuration[offset + 2] & 0x80) != 0 ? AudioDirections.Input : AudioDirections.Output;
                streaming = false;
            }
            offset += length;
        }
        return directions == AudioDirections.None ? null : directions;
    }
}
