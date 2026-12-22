using UsbHelper.Core.AvTest;
using Xunit;

namespace UsbHelper.App.Tests;

public class WavWriterTests
{
    [Fact]
    public void A_written_recording_reads_back_the_same()
    {
        var samples = new float[] { 0, 0.5f, -0.5f, 1, -1 };
        var wav = WavWriter.Write(samples, 48000);
        Assert.Equal(44 + (samples.Length * 2), wav.Length);
        var back = WavReader.ReadMono(wav, 48000);
        Assert.NotNull(back);
        Assert.Equal(samples.Length, back!.Length);
        for (var i = 0; i < samples.Length; i++)
        {
            Assert.Equal(samples[i], back[i], 0.001);
        }
    }
}
