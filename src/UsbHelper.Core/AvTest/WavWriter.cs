namespace UsbHelper.Core.AvTest;

/// <summary>Writes mono samples (-1 to 1) as a plain 16-bit PCM WAV file, so a recording can be saved and played anywhere.</summary>
public static class WavWriter
{
    public static byte[] Write(float[] samples, int sampleRate)
    {
        var data = samples.Length * 2;
        using var stream = new MemoryStream(44 + data);
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8);
        writer.Write(36 + data);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(sampleRate);
        writer.Write(sampleRate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(data);
        foreach (var sample in samples)
        {
            writer.Write((short)Math.Round(Math.Clamp(sample, -1f, 1f) * short.MaxValue));
        }
        writer.Flush();
        return stream.ToArray();
    }
}
