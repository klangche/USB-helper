using UsbHelper.Core.AvTest;

namespace UsbHelper.Core.Tests;

public class WavReaderTests
{
    private static byte[] Wav(int rate, int channels, short[] samples)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8);
        writer.Write(36 + (samples.Length * 2));
        writer.Write("WAVE"u8);
        writer.Write("fmt "u8);
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)channels);
        writer.Write(rate);
        writer.Write(rate * channels * 2);
        writer.Write((short)(channels * 2));
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(samples.Length * 2);
        foreach (var sample in samples)
        {
            writer.Write(sample);
        }
        return stream.ToArray();
    }

    [Fact]
    public void Stereo_16_bit_is_mixed_to_mono()
    {
        var samples = WavReader.ReadMono(Wav(48000, 2, [16384, -16384, 8192, 8192, 0, 0]), 48000)!;
        Assert.Equal(3, samples.Length);
        Assert.Equal(0, samples[0], 3);
        Assert.Equal(0.25, samples[1], 3);
    }

    [Fact]
    public void A_lower_rate_is_resampled_to_the_wanted_rate()
    {
        var samples = WavReader.ReadMono(Wav(24000, 1, [0, 16384, 0, 16384]), 48000)!;
        Assert.Equal(8, samples.Length);
        Assert.Equal(0.25, samples[1], 3);
    }

    [Fact]
    public void Something_that_is_not_a_wav_gives_null()
    {
        Assert.Null(WavReader.ReadMono("not a wav file at all"u8, 48000));
        Assert.Null(WavReader.ReadMono([], 48000));
    }
}
