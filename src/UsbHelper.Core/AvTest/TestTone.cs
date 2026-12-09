namespace UsbHelper.Core.AvTest;

/// <summary>
/// The audio test signal (#606), the same on every system: a short rising chirp to find the delay, a pause, then a
/// steady 1141 Hz tone for <see cref="Seconds"/>. 1141 Hz shares no whole ratio with the usual sample rates, so every
/// sample of the converter is exercised, and a lost 1, 2, 2.5, 4, 5, 10 or 20 ms of audio (a USB frame, a buffer) moves
/// the tone's phase by at least 0.88 rad, so it shows (#697); 997 Hz moves only 0.02 rad for 1 ms. The backends play
/// <see cref="Samples"/> and hand back what they record; <see cref="AudioAnalysis"/> compares the two.
/// </summary>
/// <param name="SampleRate">Samples per second, as played and recorded.</param>
/// <param name="Seconds">How long the steady tone lasts.</param>
public sealed record TestTone(int SampleRate, double Seconds)
{
    /// <summary>The steady tone's frequency in Hz.</summary>
    public const double Frequency = 1141;

    /// <summary>The peak level, half of full scale (−6 dBFS), so no converter clips.</summary>
    public const double Amplitude = 0.5;

    /// <summary>How long the chirp at the start lasts, in seconds.</summary>
    public const double ChirpSeconds = 0.1;

    /// <summary>The silence between the chirp and the tone, in seconds.</summary>
    public const double PauseSeconds = 0.1;

    /// <summary>When the steady tone starts, in seconds from the first sample.</summary>
    public static double ToneStart => ChirpSeconds + PauseSeconds;

    /// <summary>The chirp sweeps from this frequency up to <see cref="ChirpTop"/>.</summary>
    public const double ChirpBottom = 500;

    /// <summary>The chirp's top frequency: 5 kHz, or a quarter of the sample rate when that is lower.</summary>
    public double ChirpTop => Math.Min(5000, SampleRate / 4.0);

    /// <summary>The number of samples of the whole signal.</summary>
    public int Length => (int)Math.Round((ToneStart + Seconds) * SampleRate);

    /// <summary>The signal at a time in seconds from its start; 0 before and after it.</summary>
    public double ValueAt(double seconds)
    {
        if (seconds < 0)
        {
            return 0;
        }
        if (seconds < ChirpSeconds)
        {
            var phase = 2 * Math.PI * ((ChirpBottom * seconds) + ((ChirpTop - ChirpBottom) * seconds * seconds / (2 * ChirpSeconds)));
            return Amplitude * Math.Sin(phase);
        }
        if (seconds < ToneStart || seconds >= ToneStart + Seconds)
        {
            return 0;
        }
        return Amplitude * Math.Cos(2 * Math.PI * Frequency * (seconds - ToneStart));
    }

    /// <summary>The whole signal, to play.</summary>
    public float[] Samples()
    {
        var samples = new float[Length];
        for (var n = 0; n < samples.Length; n++)
        {
            samples[n] = (float)ValueAt((double)n / SampleRate);
        }
        return samples;
    }
}
