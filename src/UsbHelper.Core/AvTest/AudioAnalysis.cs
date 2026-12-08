namespace UsbHelper.Core.AvTest;

/// <summary>What kind of audio fault a hiccup is (#606).</summary>
public enum AudioHiccupKind
{
    /// <summary>The sound stopped for a while: a gap of near silence.</summary>
    Dropout,

    /// <summary>A short spike that does not belong in the tone, such as a lost or repeated buffer.</summary>
    Click,

    /// <summary>The level fell by <see cref="AudioAnalysis.LevelDropDb"/> or more for a while, without stopping.</summary>
    LevelDrop,

    /// <summary>A second in which distortion and noise rose well above the rest of the run.</summary>
    Distortion,
}

/// <summary>One tone of the multitone (#698), measured.</summary>
/// <param name="FrequencyHz">The tone's frequency.</param>
/// <param name="LevelDb">Its recorded level against the steady tone's, in dB: 0 is as loud as played, the system's own gain left out.</param>
/// <param name="IsVocal">A vocal band, judged more strictly than a bass band.</param>
public sealed record AudioBand(double FrequencyHz, double LevelDb, bool IsVocal)
{
    /// <summary>
    /// Too quiet: a vocal band <see cref="AudioAnalysis.WeakVocalDb"/> or more below the tone, a bass band
    /// <see cref="AudioAnalysis.WeakBassDb"/> or more. Vocals matter most in pro audio (#698).
    /// </summary>
    public bool IsWeak => LevelDb <= -(IsVocal ? AudioAnalysis.WeakVocalDb : AudioAnalysis.WeakBassDb);
}

/// <summary>One audio fault, timed from the start of the steady tone.</summary>
/// <param name="SizeDb">
/// A click: its peak against the tone's level. A level drop: the lowest level against the tone's level. Distortion:
/// that second's THD+N. A dropout: null.
/// </param>
public sealed record AudioHiccup(AudioHiccupKind Kind, TimeSpan At, TimeSpan Length, double? SizeDb = null);

/// <summary>
/// The audio test's result (#606), facts only: it never changes a count or a rating.
/// </summary>
/// <param name="SignalFound">False when the test signal was not found in the recording; everything else is then empty.</param>
/// <param name="Hiccups">Every fault in time order.</param>
/// <param name="ThdPlusNoiseDb">Distortion and noise against the tone over the whole run, in dB (−60 is cleaner than −40).</param>
/// <param name="Delay">The round trip from playing to recording.</param>
/// <param name="DriftPpm">
/// How much higher the tone came back than it was played, in parts per million: the player's clock ran this much faster
/// than the recorder's (negative: slower). A few ppm is normal between two devices.
/// </param>
/// <param name="LevelDb">The tone's recorded level against what was played, in dB.</param>
public sealed record AudioResult(
    bool SignalFound,
    IReadOnlyList<AudioHiccup> Hiccups,
    double? ThdPlusNoiseDb,
    TimeSpan? Delay,
    double? DriftPpm,
    double? LevelDb)
{
    /// <summary>Nothing found: no test signal in the recording.</summary>
    public static AudioResult NotFound { get; } = new(false, [], null, null, null, null);

    public int Count(AudioHiccupKind kind) => Hiccups.Count(hiccup => hiccup.Kind == kind);

    /// <summary>The multitone's tones, bass first (#698); empty when the recording stops before the multitone.</summary>
    public IReadOnlyList<AudioBand> Bands { get; init; } = [];

    /// <summary>The bands that came back too quiet (#698).</summary>
    public IReadOnlyList<AudioBand> WeakBands => [.. Bands.Where(band => band.IsWeak)];
}

/// <summary>
/// Compares what was recorded with the <see cref="TestTone"/> that was played (#606), the same on every system: the
/// backends only hand in samples. It finds the delay from the chirp, then follows the tone in short blocks, fitting its
/// level and phase in each, and looks at what is left over:
/// <list type="bullet">
/// <item>Dropouts: stretches of near silence.</item>
/// <item>Clicks: single spikes in what is left over, far above its noise.</item>
/// <item>Distortion and noise: what is left over against the tone (THD+N), over the run and per second.</item>
/// <item>Level drops, the round-trip delay, and the drift between the two clocks.</item>
/// <item>Each bass and vocal tone of the multitone (#698), against the steady tone's level.</item>
/// </list>
/// </summary>
public static class AudioAnalysis
{
    /// <summary>A stretch quieter than this, against the tone's level, is a dropout (−20 dB).</summary>
    public const double SilenceRatio = 0.1;

    /// <summary>A level this many dB below the tone's level for <see cref="LevelDropLength"/> is a level drop.</summary>
    public const double LevelDropDb = 3;

    /// <summary>How long a level must stay low to count as a level drop.</summary>
    public static readonly TimeSpan LevelDropLength = TimeSpan.FromMilliseconds(100);

    /// <summary>A second whose THD+N is this many dB above the run's typical second is a distortion hiccup.</summary>
    public const double DistortionRiseDb = 10;

    /// <summary>A vocal band this many dB below the tone is weak (#698).</summary>
    public const double WeakVocalDb = 6;

    /// <summary>A bass band this many dB below the tone is weak (#698): bass may roll off more than vocals.</summary>
    public const double WeakBassDb = 12;

    // Not measured at each end of the multitone.
    private const double MultitoneGuardSeconds = 0.05;

    /// <summary>The longest round-trip delay looked for.</summary>
    public static readonly TimeSpan LongestDelay = TimeSpan.FromSeconds(1);

    // The tone is followed in blocks this long: short enough to follow a level change, long enough for ten periods.
    private const double BlockSeconds = 0.01;

    // Not judged at each end of the tone.
    private const double GuardSeconds = 0.02;

    // Silence is looked for in windows this long, two periods of the tone.
    private const double SilenceWindowSeconds = 0.002;

    // Spikes closer than this are one click.
    private const double ClickMergeSeconds = 0.005;

    // The chirp must match at least this well (normalised correlation) to count as found.
    private const double FoundCorrelation = 0.5;

    /// <summary>Analyses a recording of <paramref name="tone"/> at the tone's sample rate.</summary>
    public static AudioResult Analyze(TestTone tone, ReadOnlySpan<float> recorded)
    {
        var rate = tone.SampleRate;
        var delay = FindDelay(tone, recorded);
        if (delay is not { } lag)
        {
            return AudioResult.NotFound;
        }
        // The tone's first and last moments are a step in the signal, not a fault: a short guard at each end is not judged.
        var guard = (int)Math.Round(GuardSeconds * rate);
        var start = lag + (int)Math.Round(TestTone.ToneStart * rate) + guard;
        var end = Math.Min(recorded.Length, start - guard + (int)Math.Round(tone.Seconds * rate) - guard);
        var block = Math.Max(1, (int)Math.Round(BlockSeconds * rate));
        if (end - start < block)
        {
            return AudioResult.NotFound;
        }
        var length = end - start;
        var x = recorded.Slice(start, length);

        // Each block's own fit of the tone, and what is left over.
        var blocks = length / block;
        var amplitude = new double[blocks];
        var phase = new double[blocks];
        var residual = new double[blocks * block];
        var fitted = new double[blocks * block];
        var omega = 2 * Math.PI * TestTone.Frequency / rate;
        for (var b = 0; b < blocks; b++)
        {
            // The tone with a level that may change evenly across the block (a fade is not a fault), fitted by least squares.
            var from = b * block;
            var mid = from + ((block - 1) / 2.0);
            var weights = Fit(x, from, block, i => [Math.Cos(omega * i), Math.Sin(omega * i), (i - mid) / block * Math.Cos(omega * i), (i - mid) / block * Math.Sin(omega * i)]);
            amplitude[b] = Math.Sqrt((weights[0] * weights[0]) + (weights[1] * weights[1]));
            phase[b] = Math.Atan2(weights[1], weights[0]);
            for (var i = from; i < from + block; i++)
            {
                var slope = (i - mid) / block;
                var fit = ((weights[0] + (slope * weights[2])) * Math.Cos(omega * i)) + ((weights[1] + (slope * weights[3])) * Math.Sin(omega * i));
                fitted[i] = fit;
                residual[i] = x[i] - fit;
            }
        }
        var level = Median(amplitude);
        if (level < 1e-6)
        {
            return AudioResult.NotFound;
        }

        var hiccups = new List<AudioHiccup>();
        var silent = Silence(x[..(blocks * block)], level * SilenceRatio, Math.Max(1, (int)Math.Round(SilenceWindowSeconds * rate)));
        foreach (var (from, to) in Runs(silent))
        {
            hiccups.Add(new AudioHiccup(AudioHiccupKind.Dropout, Time(from, rate), Time(to - from, rate)));
        }
        // A block that touches a dropout has its edges in what is left over: it is not judged again.
        var touched = new bool[blocks];
        for (var i = 0; i < silent.Length; i++)
        {
            if (silent[i])
            {
                var b = i / block;
                touched[Math.Max(0, b - 1)] = touched[b] = touched[Math.Min(blocks - 1, b + 1)] = true;
            }
        }

        var clicks = Clicks(residual, touched, block, level, rate);
        clicks.AddRange(PhaseJumps(phase, amplitude, touched, clicks, level, block, rate));
        hiccups.AddRange(clicks);
        hiccups.AddRange(LevelDrops(amplitude, touched, level, block, rate));
        var clickBlocks = new HashSet<int>(clicks.Select(click => (int)(click.At.TotalSeconds * rate) / block));
        var (thd, distortion) = Distortion(residual, fitted, touched, clickBlocks, block, rate, guard);

        var offset = Time(guard, rate);
        var levelDb = 20 * Math.Log10(level / TestTone.Amplitude);
        var drift = Drift(phase, amplitude, touched, level, block, rate);
        return new AudioResult(
            true,
            [.. hiccups.Select(hiccup => hiccup with { At = hiccup.At + offset }).Concat(distortion).OrderBy(hiccup => hiccup.At)],
            thd,
            Time(lag, rate),
            drift,
            levelDb)
        {
            Bands = Bands(tone, recorded, lag, levelDb, drift ?? 0),
        };
    }

    // Each multitone tone's level (#698), by its correlation with a cosine and a sine of its frequency over the multitone,
    // less its ends; the tones are far apart, so each sees almost none of the others. Against the played level and the
    // steady tone's, so the system's own gain is left out. The clocks' drift moves every tone and the multitone's start
    // (a player that runs fast plays higher and sooner), so both are corrected: uncorrected, a few hundred ppm took 4 kHz
    // out of the window's reach. Empty when the recording stops before the multitone's end.
    private static List<AudioBand> Bands(TestTone tone, ReadOnlySpan<float> recorded, int lag, double toneDb, double driftPpm)
    {
        var rate = tone.SampleRate;
        var faster = 1 + (driftPpm * 1e-6);
        var start = lag + (int)Math.Round(tone.MultitoneStart / faster * rate);
        var guard = (int)Math.Round(MultitoneGuardSeconds * rate);
        var count = (int)Math.Round(TestTone.MultitoneSeconds / faster * rate) - (2 * guard);
        if (start + guard + count > recorded.Length)
        {
            return [];
        }
        var x = recorded.Slice(start + guard, count);
        var bands = new List<AudioBand>();
        foreach (var frequency in tone.MultitoneFrequencies)
        {
            var omega = 2 * Math.PI * frequency * faster / rate;
            double cos = 0, sin = 0;
            for (var n = 0; n < count; n++)
            {
                cos += x[n] * Math.Cos(omega * n);
                sin += x[n] * Math.Sin(omega * n);
            }
            var amplitude = 2 * Math.Sqrt((cos * cos) + (sin * sin)) / count;
            var db = (20 * Math.Log10(Math.Max(amplitude, 1e-12) / tone.MultitoneAmplitude)) - toneDb;
            bands.Add(new AudioBand(frequency, db, TestTone.VocalFrequencies.Contains(frequency)));
        }
        return bands;
    }

    // The lag at which the chirp matches best, or null when it does not match well anywhere.
    private static int? FindDelay(TestTone tone, ReadOnlySpan<float> recorded)
    {
        var rate = tone.SampleRate;
        var chirp = new double[(int)Math.Round(TestTone.ChirpSeconds * rate)];
        var chirpEnergy = 0.0;
        for (var i = 0; i < chirp.Length; i++)
        {
            chirp[i] = tone.ValueAt((double)i / rate);
            chirpEnergy += chirp[i] * chirp[i];
        }
        var lags = Math.Min((int)(LongestDelay.TotalSeconds * rate), recorded.Length - chirp.Length);
        if (lags < 0 || chirpEnergy == 0)
        {
            return null;
        }
        // The window's energy slides with the lag.
        var energy = 0.0;
        for (var i = 0; i < chirp.Length; i++)
        {
            energy += recorded[i] * (double)recorded[i];
        }
        var best = (Lag: -1, Score: 0.0);
        for (var lag = 0; lag <= lags; lag++)
        {
            if (lag > 0)
            {
                var gone = recorded[lag - 1];
                var come = recorded[lag + chirp.Length - 1];
                energy += (come * (double)come) - (gone * (double)gone);
            }
            if (energy <= 1e-12)
            {
                continue;
            }
            var sum = 0.0;
            for (var i = 0; i < chirp.Length; i++)
            {
                sum += chirp[i] * recorded[lag + i];
            }
            var score = sum / Math.Sqrt(chirpEnergy * energy);
            if (score > best.Score)
            {
                best = (lag, score);
            }
        }
        return best.Score >= FoundCorrelation ? best.Lag : null;
    }

    // The least-squares weights of a few basis functions over one block (normal equations, solved by elimination).
    private static double[] Fit(ReadOnlySpan<float> x, int from, int count, Func<int, double[]> basis)
    {
        const int size = 4;
        var matrix = new double[size, size + 1];
        for (var i = from; i < from + count; i++)
        {
            var values = basis(i);
            for (var row = 0; row < size; row++)
            {
                for (var column = 0; column < size; column++)
                {
                    matrix[row, column] += values[row] * values[column];
                }
                matrix[row, size] += values[row] * x[i];
            }
        }
        for (var pivot = 0; pivot < size; pivot++)
        {
            var best = pivot;
            for (var row = pivot + 1; row < size; row++)
            {
                if (Math.Abs(matrix[row, pivot]) > Math.Abs(matrix[best, pivot]))
                {
                    best = row;
                }
            }
            if (Math.Abs(matrix[best, pivot]) < 1e-12)
            {
                return new double[size];
            }
            for (var column = 0; column <= size; column++)
            {
                (matrix[pivot, column], matrix[best, column]) = (matrix[best, column], matrix[pivot, column]);
            }
            for (var row = 0; row < size; row++)
            {
                if (row != pivot)
                {
                    var factor = matrix[row, pivot] / matrix[pivot, pivot];
                    for (var column = pivot; column <= size; column++)
                    {
                        matrix[row, column] -= factor * matrix[pivot, column];
                    }
                }
            }
        }
        var weights = new double[size];
        for (var row = 0; row < size; row++)
        {
            weights[row] = matrix[row, size] / matrix[row, row];
        }
        return weights;
    }

    // Each sample in a window whose loudest sample is below the threshold.
    private static bool[] Silence(ReadOnlySpan<float> x, double threshold, int window)
    {
        var silent = new bool[x.Length];
        for (var from = 0; from < x.Length; from += window)
        {
            var to = Math.Min(x.Length, from + window);
            var peak = 0.0;
            for (var i = from; i < to; i++)
            {
                peak = Math.Max(peak, Math.Abs(x[i]));
            }
            if (peak < threshold)
            {
                Array.Fill(silent, true, from, to - from);
            }
        }
        return silent;
    }

    private static List<AudioHiccup> Clicks(double[] residual, bool[] touched, int block, double level, int rate)
    {
        // The leftover's own noise, robustly: a click stands far above it, and above a tenth of the tone.
        var kept = residual.Where((_, i) => !touched[i / block]).Select(Math.Abs).ToArray();
        if (kept.Length == 0)
        {
            return [];
        }
        var noise = Median(kept) / 0.6745;
        var threshold = Math.Max(level * SilenceRatio, 10 * noise);
        var merge = Math.Max(1, (int)Math.Round(ClickMergeSeconds * rate));
        var clicks = new List<AudioHiccup>();
        int? first = null;
        var last = 0;
        var peak = 0.0;
        for (var i = 0; i <= residual.Length; i++)
        {
            var spike = i < residual.Length && !touched[i / block] && Math.Abs(residual[i]) > threshold;
            if (spike && first != null && i - last <= merge)
            {
                last = i;
                peak = Math.Max(peak, Math.Abs(residual[i]));
                continue;
            }
            if (first is { } begun && (spike || i == residual.Length))
            {
                clicks.Add(new AudioHiccup(AudioHiccupKind.Click, Time(begun, rate), Time(last - begun + 1, rate), 20 * Math.Log10(peak / level)));
                first = null;
            }
            if (spike)
            {
                first = last = i;
                peak = Math.Abs(residual[i]);
            }
        }
        return clicks;
    }

    // A lost or repeated buffer that ends on a block's edge leaves no spike inside a block: the tone's phase jumps from one
    // block to the next instead. A jump of more than this many radians is a click, unless a click is already there.
    private const double PhaseJumpRadians = 0.2;

    private static IEnumerable<AudioHiccup> PhaseJumps(double[] phase, double[] amplitude, bool[] touched, List<AudioHiccup> clicks,
        double level, int block, int rate)
    {
        var near = TimeSpan.FromSeconds(BlockSeconds);
        for (var b = 1; b < phase.Length; b++)
        {
            if (touched[b] || touched[b - 1] || amplitude[b] < level / 2 || amplitude[b - 1] < level / 2)
            {
                continue;
            }
            var jump = Math.Abs(Math.IEEERemainder(phase[b] - phase[b - 1], 2 * Math.PI));
            var at = Time(b * block, rate);
            if (jump > PhaseJumpRadians && !clicks.Any(click => (click.At - at).Duration() <= near))
            {
                // The step in the waveform a jump makes, at most: 2 sin(jump / 2) of the tone's level.
                yield return new AudioHiccup(AudioHiccupKind.Click, at, TimeSpan.Zero, 20 * Math.Log10(2 * Math.Sin(jump / 2)));
            }
        }
    }

    private static IEnumerable<AudioHiccup> LevelDrops(double[] amplitude, bool[] touched, double level, int block, int rate)
    {
        var low = amplitude.Select((value, b) => !touched[b] && 20 * Math.Log10(Math.Max(value, 1e-12) / level) <= -LevelDropDb).ToArray();
        var shortest = (int)Math.Ceiling(LevelDropLength.TotalSeconds * rate / block);
        foreach (var (from, to) in Runs(low).Where(run => run.To - run.From >= shortest))
        {
            var lowest = amplitude[from..to].Min();
            yield return new AudioHiccup(AudioHiccupKind.LevelDrop, Time(from * block, rate), Time((to - from) * block, rate),
                20 * Math.Log10(Math.Max(lowest, 1e-12) / level));
        }
    }

    // THD+N over the run, and the whole seconds of the tone well above its typical second (those with a dropout or click are
    // left out). Seconds are counted from the tone's start, so they are timed as the tone is.
    private static (double? Overall, List<AudioHiccup> Seconds) Distortion(double[] residual, double[] fitted, bool[] touched,
        HashSet<int> clickBlocks, int block, int rate, int guard)
    {
        double noise = 0, signal = 0;
        var seconds = new Dictionary<int, (double Noise, double Signal, int Samples, bool Clean)>();
        for (var i = 0; i < residual.Length; i++)
        {
            var b = i / block;
            var second = (i + guard) / rate;
            var sum = seconds.GetValueOrDefault(second, (0, 0, 0, true));
            if (!touched[b] && !clickBlocks.Contains(b))
            {
                noise += residual[i] * residual[i];
                signal += fitted[i] * fitted[i];
                seconds[second] = (sum.Noise + (residual[i] * residual[i]), sum.Signal + (fitted[i] * fitted[i]), sum.Samples + 1, sum.Clean);
            }
            else
            {
                seconds[second] = sum with { Clean = false };
            }
        }
        if (signal <= 0)
        {
            return (null, []);
        }
        var overall = Db(noise, signal);
        // Only whole, clean seconds are compared: a part second at either end of the guard is too short.
        var perSecond = seconds.Where(each => each.Value.Clean && each.Value.Samples > rate / 2 && each.Value.Signal > 0)
            .Select(each => (Second: each.Key, Db: Db(each.Value.Noise, each.Value.Signal))).ToList();
        if (perSecond.Count < 3)
        {
            return (overall, []);
        }
        var typical = Median([.. perSecond.Select(second => second.Db)]);
        return (overall, [.. perSecond.Where(second => second.Db >= typical + DistortionRiseDb)
            .Select(second => new AudioHiccup(AudioHiccupKind.Distortion, TimeSpan.FromSeconds(second.Second), TimeSpan.FromSeconds(1), second.Db))]);
    }

    // The drift from how the tone's phase moves over one second, block by block; the median so a dropout's jump is ignored.
    private static double? Drift(double[] phase, double[] amplitude, bool[] touched, double level, int block, int rate)
    {
        var span = Math.Max(1, (int)Math.Round((double)rate / block)); // one second of blocks
        var steps = new List<double>();
        for (var b = 0; b + span < phase.Length; b++)
        {
            if (touched[b] || touched[b + span] || amplitude[b] < level / 2 || amplitude[b + span] < level / 2)
            {
                continue;
            }
            var step = phase[b + span] - phase[b];
            step = Math.IEEERemainder(step, 2 * Math.PI);
            steps.Add(step / (span * block / (double)rate));
        }
        if (steps.Count == 0)
        {
            return null;
        }
        // A tone ε higher, A cos(ω(1+ε)t − φ0), fits as A cos(ωt − φ) with φ = φ0 − ωεt: its phase falls over time.
        var slope = Median([.. steps]);
        return -slope / (2 * Math.PI * TestTone.Frequency) * 1e6;
    }

    private static IEnumerable<(int From, int To)> Runs(bool[] flags)
    {
        for (var i = 0; i < flags.Length; i++)
        {
            if (!flags[i])
            {
                continue;
            }
            var from = i;
            while (i < flags.Length && flags[i])
            {
                i++;
            }
            yield return (from, i);
        }
    }

    private static double Median(double[] values)
    {
        if (values.Length == 0)
        {
            return 0;
        }
        var sorted = values.Order().ToArray();
        return sorted.Length % 2 == 1 ? sorted[sorted.Length / 2] : (sorted[(sorted.Length / 2) - 1] + sorted[sorted.Length / 2]) / 2;
    }

    private static double Db(double noise, double signal) => 10 * Math.Log10(Math.Max(noise, 1e-20) / signal);

    private static TimeSpan Time(int samples, int rate) => TimeSpan.FromSeconds((double)samples / rate);
}
