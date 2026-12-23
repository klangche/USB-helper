using UsbHelper.Core.AvTest;

namespace UsbHelper.Core.Tests;

public class MicrophoneAnalysisTests
{
    [Fact]
    public void A_half_scale_sine_reads_minus_six_dB_peak()
    {
        var samples = Enumerable.Range(0, 48000).Select(i => 0.5f * (float)Math.Sin(2 * Math.PI * 1000 * i / 48000)).ToArray();
        var result = MicrophoneAnalysis.Analyze(samples, 48000);
        Assert.Equal(1, result.Seconds, 3);
        Assert.Equal(-6.02, result.PeakDb, 1);
        Assert.Equal(-9.03, result.RmsDb, 1);
        Assert.Equal(0, result.ClippedSamples);
        Assert.False(result.IsSilent);
    }

    [Fact]
    public void All_zero_is_silent()
    {
        var result = MicrophoneAnalysis.Analyze(new float[4800], 48000);
        Assert.True(result.IsSilent);
        Assert.Equal(0.1, result.SilentSeconds, 3);
    }

    [Fact]
    public void Full_scale_samples_count_as_clipped_and_a_zero_run_is_measured()
    {
        float[] samples = [0.2f, 1f, -1f, 0f, 0f, 0f, 0.3f];
        var result = MicrophoneAnalysis.Analyze(samples, 10);
        Assert.Equal(2, result.ClippedSamples);
        Assert.Equal(0.3, result.SilentSeconds, 3);
        Assert.Equal(0, result.PeakDb, 3);
    }

    [Fact]
    public void An_empty_recording_is_silent()
    {
        Assert.True(MicrophoneAnalysis.Analyze([], 48000).IsSilent);
    }
}
