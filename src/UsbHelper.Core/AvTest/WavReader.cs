namespace UsbHelper.Core.AvTest;

/// <summary>
/// Reads a plain WAV file (16, 24 or 32-bit PCM, or 32-bit float; any channels and sample rate) into mono samples at a
/// chosen rate (#900). It lets the test tone be a nicer, musical file that drops into the app's resources. Anything it
/// cannot read gives null, and the plain test tone plays instead.
/// </summary>
public static class WavReader
{
    /// <summary>The longest tone read, in seconds; longer files are cut.</summary>
    public const double MaxSeconds = 30;

    public static float[]? ReadMono(ReadOnlySpan<byte> file, int sampleRate)
    {
        if (file.Length < 12 || !Is(file, 0, "RIFF") || !Is(file, 8, "WAVE"))
        {
            return null;
        }
        int format = 0, channels = 0, rate = 0, bits = 0;
        var position = 12;
        while (position + 8 <= file.Length)
        {
            var size = BitConverter.ToInt32(file.Slice(position + 4, 4));
            var body = position + 8;
            if (Is(file, position, "fmt ") && size >= 16 && body + 16 <= file.Length)
            {
                format = BitConverter.ToUInt16(file.Slice(body, 2));
                channels = BitConverter.ToUInt16(file.Slice(body + 2, 2));
                rate = BitConverter.ToInt32(file.Slice(body + 4, 4));
                bits = BitConverter.ToUInt16(file.Slice(body + 14, 2));
            }
            else if (Is(file, position, "data"))
            {
                var length = Math.Clamp(size, 0, file.Length - body);
                return channels > 0 && rate > 0 ? Decode(file.Slice(body, length), format, channels, rate, bits, sampleRate) : null;
            }
            if (size < 0)
            {
                return null;
            }
            position = body + size + (size & 1);
        }
        return null;
    }

    private static float[]? Decode(ReadOnlySpan<byte> data, int format, int channels, int rate, int bits, int sampleRate)
    {
        var bytes = bits / 8;
        var supported = (format == 1 && bits is 16 or 24 or 32) || (format == 3 && bits == 32);
        if (!supported)
        {
            return null;
        }
        var frames = data.Length / (bytes * channels);
        var mono = new float[frames];
        for (var frame = 0; frame < frames; frame++)
        {
            var sum = 0f;
            for (var channel = 0; channel < channels; channel++)
            {
                var at = ((frame * channels) + channel) * bytes;
                sum += format == 3 ? BitConverter.ToSingle(data.Slice(at, 4)) : bits switch
                {
                    16 => BitConverter.ToInt16(data.Slice(at, 2)) / 32768f,
                    24 => ((data[at] << 8) | (data[at + 1] << 16) | (data[at + 2] << 24)) / 2147483648f,
                    _ => BitConverter.ToInt32(data.Slice(at, 4)) / 2147483648f,
                };
            }
            mono[frame] = sum / channels;
        }
        var wanted = (int)(Math.Min(frames / (double)rate, MaxSeconds) * sampleRate);
        if (wanted <= 0)
        {
            return null;
        }
        var result = new float[wanted];
        for (var i = 0; i < wanted; i++)
        {
            // Linear steps between the two nearest source samples.
            var source = i * (double)rate / sampleRate;
            var low = Math.Min((int)source, frames - 1);
            var high = Math.Min(low + 1, frames - 1);
            result[i] = (float)(mono[low] + ((mono[high] - mono[low]) * (source - low)));
        }
        return result;
    }

    private static bool Is(ReadOnlySpan<byte> file, int at, string tag) =>
        at + 4 <= file.Length && file[at] == tag[0] && file[at + 1] == tag[1] && file[at + 2] == tag[2] && file[at + 3] == tag[3];
}
