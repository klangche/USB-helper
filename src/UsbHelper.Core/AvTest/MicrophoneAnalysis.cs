namespace UsbHelper.Core.AvTest;

/// <summary>What a short recording from a microphone shows (#872): facts only, never a rating.</summary>
/// <param name="Seconds">How long the recording is.</param>
/// <param name="PeakDb">The loudest sample, in dBFS (0 is full scale); −∞ for pure silence.</param>
/// <param name="RmsDb">The average level, in dBFS.</param>
/// <param name="ClippedSamples">Samples at full scale: a signal that was too loud for the converter.</param>
/// <param name="SilentSeconds">The longest run of digital silence (all samples exactly zero), in seconds.</param>
public sealed record MicrophoneResult(double Seconds, double PeakDb, double RmsDb, int ClippedSamples, double SilentSeconds)
{
    /// <summary>Every sample is exactly zero: the microphone gave no signal at all (muted, blocked or not permitted).</summary>
    public bool IsSilent => double.IsNegativeInfinity(PeakDb);
}

/// <summary>Measures a microphone recording (#872). Pure arithmetic, so it behaves the same on every system.</summary>
public static class MicrophoneAnalysis
{
    /// <summary>A sample this close to full scale counts as clipped.</summary>
    public const float ClipLevel = 0.999f;

    public static MicrophoneResult Analyze(ReadOnlySpan<float> samples, int sampleRate)
    {
        if (samples.IsEmpty || sampleRate <= 0)
        {
            return new MicrophoneResult(0, double.NegativeInfinity, double.NegativeInfinity, 0, 0);
        }
        var peak = 0f;
        var sum = 0.0;
        var clipped = 0;
        var run = 0;
        var longest = 0;
        foreach (var sample in samples)
        {
            var size = Math.Abs(sample);
            peak = Math.Max(peak, size);
            sum += (double)sample * sample;
            if (size >= ClipLevel)
            {
                clipped++;
            }
            if (sample == 0f)
            {
                longest = Math.Max(longest, ++run);
            }
            else
            {
                run = 0;
            }
        }
        return new MicrophoneResult(
            samples.Length / (double)sampleRate,
            Db(peak),
            Db(Math.Sqrt(sum / samples.Length)),
            clipped,
            longest / (double)sampleRate);
    }

    private static double Db(double level) => level <= 0 ? double.NegativeInfinity : 20 * Math.Log10(level);
}
