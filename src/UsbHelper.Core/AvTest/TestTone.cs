namespace UsbHelper.Core.AvTest;

/// <summary>
/// The audio test signal (#606), the same on every system: a short rising chirp to find the delay, a pause, then a
/// steady 1141 Hz tone for <see cref="Seconds"/>, another pause, and a multitone of bass and vocal tones (#698) for
/// <see cref="MultitoneSeconds"/>. 1141 Hz shares no whole ratio with the usual sample rates, so every sample of the
/// converter is exercised, and a lost 1, 2, 2.5, 4, 5, 10 or 20 ms of audio (a USB frame, a buffer) moves the tone's
/// phase by at least 0.88 rad, so it shows (#697); 997 Hz moves only 0.02 rad for 1 ms. THD+N needs the tone alone, so
/// the bass and vocal tones come after it. They are a prime number of hertz near each octave, so no harmonic lands
/// exactly on another tone. Their phases are spread (Schroeder) and the multitone fades in and out, so it starts and
/// ends without a click. The backends play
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

    /// <summary>The bass tones of the multitone, in Hz, near 63, 125 and 250 Hz (#698).</summary>
    public static IReadOnlyList<double> BassFrequencies { get; } = [61, 127, 251];

    /// <summary>The vocal tones of the multitone, in Hz, near 500 Hz, 1, 2 and 4 kHz (#698): what pro audio needs most.</summary>
    public static IReadOnlyList<double> VocalFrequencies { get; } = [499, 1009, 2003, 4001];

    /// <summary>The silence between the steady tone and the multitone, in seconds.</summary>
    public const double MultitonePauseSeconds = 0.1;

    /// <summary>How long the multitone lasts, in seconds.</summary>
    public const double MultitoneSeconds = 1;

    /// <summary>When the multitone starts, in seconds from the first sample.</summary>
    public double MultitoneStart => ToneStart + Seconds + MultitonePauseSeconds;

    /// <summary>How long the multitone fades in and out, in seconds, so it starts and ends without a step.</summary>
    public const double MultitoneFadeSeconds = 0.01;

    /// <summary>
    /// The phase of tone <paramref name="index"/> of <paramref name="count"/> (Schroeder): spread so the tones never all
    /// peak at once.
    /// </summary>
    public static double MultitonePhase(int index, int count) => -Math.PI * index * (index + 1) / count;

    /// <summary>The multitone's tones, bass first: those well below half the sample rate, which it can carry.</summary>
    public IReadOnlyList<double> MultitoneFrequencies => [.. BassFrequencies.Concat(VocalFrequencies).Where(frequency => frequency < SampleRate / 2.5)];

    /// <summary>Each multitone tone's peak: together they never pass <see cref="Amplitude"/>, so no converter clips.</summary>
    public double MultitoneAmplitude => Amplitude / MultitoneFrequencies.Count;

    /// <summary>The number of samples of the whole signal.</summary>
    public int Length => (int)Math.Round((MultitoneStart + MultitoneSeconds) * SampleRate);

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
        if (seconds >= MultitoneStart && seconds < MultitoneStart + MultitoneSeconds)
        {
            var t = seconds - MultitoneStart;
            var edge = Math.Min(t, MultitoneSeconds - t) / MultitoneFadeSeconds;
            var fade = edge >= 1 ? 1 : (1 - Math.Cos(Math.PI * edge)) / 2;
            var frequencies = MultitoneFrequencies;
            return fade * frequencies.Select((frequency, k) =>
                MultitoneAmplitude * Math.Cos((2 * Math.PI * frequency * t) + MultitonePhase(k, frequencies.Count))).Sum();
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
