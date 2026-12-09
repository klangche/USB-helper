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
/// Compares what was recorded with the <see cref="TestTone"/> that was played (#606, #697), the same on every system: the
/// backends only hand in samples. It finds the delay from the chirp (either polarity), then follows the tone in short
/// blocks, fitting its level, phase and any DC offset in each, and looks at what is left over:
/// <list type="bullet">
/// <item>Dropouts: stretches of near silence, and a recording that ends before the tone did.</item>
/// <item>Clicks: single spikes in what is left over, far above its noise, and jumps in the tone's phase (a lost or
/// repeated buffer).</item>
/// <item>Distortion and noise: what is left over against the tone (THD+N), over the run and per second.</item>
/// <item>Level drops, the round-trip delay, and the drift between the two clocks.</item>
/// <item>Each bass and vocal tone of the multitone (#698), against the steady tone's level.</item>
/// </list>
/// The backend must start recording before it plays, and the round trip must be under <see cref="LongestDelay"/>:
/// otherwise the chirp is not found and nothing is measured. It should keep recording for <see cref="LongestDelay"/>
/// after playback ends; when it stops with playback, the tone's last round trip is not judged. A recording shorter than
/// what was played is cut short: the rest is a dropout.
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

    /// <summary>
    /// A second cleaner than this is not a distortion hiccup, however much it rose: in a quiet room a voice would
    /// otherwise count.
    /// </summary>
    public const double DistortionFloorDb = -40;

    /// <summary>
    /// The largest drift measured, in ppm; beyond it the drift is unknown and phase jumps are not judged.
    /// </summary>
    public const double LargestDriftPpm = 3500;

    /// <summary>The longest round-trip delay looked for.</summary>
    public static readonly TimeSpan LongestDelay = TimeSpan.FromSeconds(1);

    /// <summary>
    /// The start of the tone that is not judged: through a speaker and a microphone the room's echo builds up first.
    /// </summary>
    public static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(0.3);

    // The tone is followed in blocks this long: short enough to follow a level change, long enough for eleven periods.
    private const double BlockSeconds = 0.01;

    // The end of the tone is a step in the signal, not a fault: not judged.
    private const double TailSeconds = 0.02;

    // Silence is looked for in windows this long, two periods of the tone.
    private const double SilenceWindowSeconds = 0.002;

    // Spikes closer than this are one click: two blocks, as for phase jumps, so one lost frame is one click.
    private const double ClickMergeSeconds = 0.02;

    // Not judged at the tone's end: its end moves with drift and with audio lost on the way.
    private const double EndSlackSeconds = 0.05;

    private const double EndSlackPpm = 1000;

    // A jump in the tone's phase of more than this many radians is a click.
    private const double PhaseJumpRadians = 0.2;

    // The chirp must match at least this well (normalised correlation, either polarity) to count as found.
    private const double FoundCorrelation = 0.5;

    /// <summary>Analyses a recording of <paramref name="tone"/> at the tone's sample rate.</summary>
    public static AudioResult Analyze(TestTone tone, ReadOnlySpan<float> recorded)
    {
        var rate = tone.SampleRate;
        if (FindDelay(tone, recorded) is not var (lag, gain))
        {
            return AudioResult.NotFound;
        }
        var block = Math.Max(1, (int)Math.Round(BlockSeconds * rate));
        var settle = (int)Math.Round(SettleTime.TotalSeconds * rate);
        var toneStart = lag + (int)Math.Round(TestTone.ToneStart * rate);
        var start = toneStart + settle;
        // The tone's end in the recording moves with drift and with audio lost on the way: the last EndSlack (and the tail
        // step) is not judged, so neither looks like a dropout.
        var toneEnd = toneStart + (int)Math.Round(tone.Seconds * rate);
        var slack = (int)Math.Round((EndSlackSeconds + (EndSlackPpm * 1e-6 * tone.Seconds) + TailSeconds) * rate);
        var end = Math.Min(recorded.Length, toneEnd - slack);
        // Stopped before the player did: that part is missing, and that is a dropout. A recording that stops when
        // playback ends is not cut short: only its last round trip is missing, and that is not judged.
        // The steady tone's end as played: the multitone after it (#698) is not this check's.
        var cutShort = recorded.Length < (int)Math.Round((TestTone.ToneStart + tone.Seconds) * rate);
        var blocks = Math.Max(0, (end - start) / block);
        var x = blocks > 0 ? recorded.Slice(start, blocks * block) : [];
        var offset = Time(settle, rate);

        var fit = FitBlocks(x, blocks, block, rate);
        // The tone's level: the median of the blocks that sound, so a long silence (an unplug) does not pull it down and
        // normal variation does not push it to the peaks; the chirp's when the tone is mostly gone.
        var chirpLevel = Math.Abs(gain) * TestTone.Amplitude;
        var loud = Percentile(fit.Amplitude, 0.9);
        var sounding = fit.Amplitude.Where(amplitude => amplitude >= loud * SilenceRatio).ToArray();
        var typical = Percentile(sounding, 0.5);
        var level = sounding.Length >= Math.Max(1, blocks / 10) && typical >= chirpLevel / 4 ? typical : chirpLevel;
        if (level < 1e-6)
        {
            return AudioResult.NotFound;
        }

        var hiccups = new List<AudioHiccup>();
        var silent = Silence(x, level * SilenceRatio, Math.Max(1, (int)Math.Round(SilenceWindowSeconds * rate)));
        var dropouts = Runs(silent).ToList();
        // A recording cut short: the rest of the tone is a dropout, joined to one that already runs to the end.
        if (cutShort)
        {
            var joined = dropouts.Count > 0 && dropouts[^1].To == x.Length;
            var from = joined ? dropouts[^1].From : Math.Max(0, recorded.Length - start);
            if (joined)
            {
                dropouts.RemoveAt(dropouts.Count - 1);
            }
            dropouts.Add((from, toneEnd - start));
        }
        hiccups.AddRange(dropouts.Select(run => new AudioHiccup(AudioHiccupKind.Dropout, Time(run.From, rate) + offset, Time(run.To - run.From, rate))));

        // A block next to a dropout has its edges in what is left over: it is not judged again.
        var touched = new bool[blocks];
        for (var i = 0; i < silent.Length; i++)
        {
            if (silent[i])
            {
                var b = i / block;
                touched[Math.Max(0, b - 1)] = touched[b] = touched[Math.Min(blocks - 1, b + 1)] = true;
            }
        }

        // The tone's steady phase change from the drift, so only what departs from it is a jump.
        var phaseRate = PhaseRate(fit, touched, level, block, rate);
        // Near the edge of what can be told apart the drift is not trusted, and neither are jumps measured against it.
        var trusted = phaseRate is { } measured && Math.Abs(-measured / (2 * Math.PI * TestTone.Frequency) * 1e6) <= LargestDriftPpm;
        var clicks = Clicks(fit, touched, block, level, rate);
        if (trusted)
        {
            clicks.AddRange(PhaseJumps(fit, touched, clicks, level, block, rate, phaseRate!.Value));
        }
        hiccups.AddRange(clicks.Select(click => click with { At = click.At + offset }));
        hiccups.AddRange(LevelDrops(fit.Amplitude, touched, level, block, rate).Select(drop => drop with { At = drop.At + offset }));
        var clickBlocks = clicks.Select(click => (int)(click.At.TotalSeconds * rate) / block).ToHashSet();
        var (thd, distortion) = Distortion(fit, touched, clickBlocks, block, rate, settle);
        hiccups.AddRange(distortion);

        var levelDb = 20 * Math.Log10(level / TestTone.Amplitude);
        double? drift = trusted ? -phaseRate!.Value / (2 * Math.PI * TestTone.Frequency) * 1e6 : null;
        return new AudioResult(
            true,
            [.. hiccups.OrderBy(hiccup => hiccup.At)],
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

    // Each block's fit: the tone's level and phase, its energy, and what is left over.
    private sealed record Blocks(double[] Amplitude, double[] Phase, double[] Signal, double[] Leftover, float[] Residual);

    // The tone with a DC offset and a level that may change evenly across the block (a fade is not a fault), fitted by
    // least squares in each block.
    private static Blocks FitBlocks(ReadOnlySpan<float> x, int blocks, int block, int rate)
    {
        var fit = new Blocks(new double[blocks], new double[blocks], new double[blocks], new double[blocks], new float[blocks * block]);
        var omega = 2 * Math.PI * TestTone.Frequency / rate;
        Span<double> basis = stackalloc double[Terms];
        Span<double> matrix = stackalloc double[Terms * (Terms + 1)];
        Span<double> weights = stackalloc double[Terms];
        for (var b = 0; b < blocks; b++)
        {
            var from = b * block;
            var mid = from + ((block - 1) / 2.0);
            matrix.Clear();
            for (var i = from; i < from + block; i++)
            {
                Basis(basis, i, omega, mid, block);
                for (var row = 0; row < Terms; row++)
                {
                    for (var column = 0; column < Terms; column++)
                    {
                        matrix[(row * (Terms + 1)) + column] += basis[row] * basis[column];
                    }
                    matrix[(row * (Terms + 1)) + Terms] += basis[row] * x[i];
                }
            }
            Solve(matrix, weights);
            fit.Amplitude[b] = Math.Sqrt((weights[1] * weights[1]) + (weights[2] * weights[2]));
            fit.Phase[b] = Math.Atan2(weights[2], weights[1]);
            for (var i = from; i < from + block; i++)
            {
                Basis(basis, i, omega, mid, block);
                var toneValue = (weights[1] * basis[1]) + (weights[2] * basis[2]) + (weights[3] * basis[3]) + (weights[4] * basis[4]);
                var left = x[i] - weights[0] - toneValue;
                fit.Residual[i] = (float)left;
                fit.Signal[b] += toneValue * toneValue;
                fit.Leftover[b] += left * left;
            }
        }
        return fit;
    }

    private const int Terms = 5;

    // DC, the tone's cosine and sine, and the two again scaled by the time from the block's middle.
    private static void Basis(Span<double> basis, int i, double omega, double mid, int block)
    {
        var cosine = Math.Cos(omega * i);
        var sine = Math.Sin(omega * i);
        var slope = (i - mid) / block;
        basis[0] = 1;
        basis[1] = cosine;
        basis[2] = sine;
        basis[3] = slope * cosine;
        basis[4] = slope * sine;
    }

    // Solves the normal equations by elimination; all zero when they are singular.
    private static void Solve(Span<double> matrix, Span<double> weights)
    {
        const int width = Terms + 1;
        for (var pivot = 0; pivot < Terms; pivot++)
        {
            var best = pivot;
            for (var row = pivot + 1; row < Terms; row++)
            {
                if (Math.Abs(matrix[(row * width) + pivot]) > Math.Abs(matrix[(best * width) + pivot]))
                {
                    best = row;
                }
            }
            if (Math.Abs(matrix[(best * width) + pivot]) < 1e-12)
            {
                weights.Clear();
                return;
            }
            for (var column = 0; column < width; column++)
            {
                (matrix[(pivot * width) + column], matrix[(best * width) + column]) = (matrix[(best * width) + column], matrix[(pivot * width) + column]);
            }
            for (var row = 0; row < Terms; row++)
            {
                if (row != pivot)
                {
                    var factor = matrix[(row * width) + pivot] / matrix[(pivot * width) + pivot];
                    for (var column = pivot; column < width; column++)
                    {
                        matrix[(row * width) + column] -= factor * matrix[(pivot * width) + column];
                    }
                }
            }
        }
        for (var row = 0; row < Terms; row++)
        {
            weights[row] = matrix[(row * width) + Terms] / matrix[(row * width) + row];
        }
    }

    // The lag at which the chirp matches best, either polarity, with the gain there; null when it matches well nowhere.
    private static (int Lag, double Gain)? FindDelay(TestTone tone, ReadOnlySpan<float> recorded)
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
        // First every step-th lag with every step-th sample (the chirp stays well under the thinned rate's Nyquist), then
        // every lag around the best: about step² times fewer multiplications.
        var step = Math.Max(1, (int)(rate / (2.5 * tone.ChirpTop)));
        (int Lag, double Score, double Gain) best = (-1, 0.0, 0.0);
        var thinned = step == 1 ? chirpEnergy : ChirpEnergy(chirp, step);
        for (var lag = 0; lag <= lags; lag += step)
        {
            best = Better(best, lag, Match(chirp, recorded, lag, step, thinned));
        }
        if (step > 1 && best.Lag >= 0)
        {
            var around = best.Lag;
            best = (-1, 0, 0);
            for (var lag = Math.Max(0, around - (2 * step)); lag <= Math.Min(lags, around + (2 * step)); lag++)
            {
                best = Better(best, lag, Match(chirp, recorded, lag, 1, chirpEnergy));
            }
        }
        return best.Score >= FoundCorrelation ? (best.Lag, best.Gain) : null;
    }

    private static (int Lag, double Score, double Gain) Better((int Lag, double Score, double Gain) best, int lag, (double Score, double Gain)? match) =>
        match is { } found && found.Score > best.Score ? (lag, found.Score, found.Gain) : best;

    // How well the chirp matches at this lag over every n-th sample (normalised correlation, either polarity, since a
    // path that flips the waveform is common in analogue and speaker-to-microphone paths), and the gain there.
    private static (double Score, double Gain)? Match(double[] chirp, ReadOnlySpan<float> recorded, int lag, int every, double chirpEnergy)
    {
        double sum = 0, energy = 0;
        for (var i = 0; i < chirp.Length; i += every)
        {
            var value = recorded[lag + i];
            sum += chirp[i] * value;
            energy += value * (double)value;
        }
        return energy <= 1e-12 ? null : (Math.Abs(sum) / Math.Sqrt(chirpEnergy * energy), sum / chirpEnergy);
    }

    private static double ChirpEnergy(double[] chirp, int every)
    {
        var energy = 0.0;
        for (var i = 0; i < chirp.Length; i += every)
        {
            energy += chirp[i] * chirp[i];
        }
        return energy;
    }

    // Each sample in a window whose swing (half of loudest minus quietest, so a DC offset does not count) is below the
    // threshold.
    private static bool[] Silence(ReadOnlySpan<float> x, double threshold, int window)
    {
        var silent = new bool[x.Length];
        for (var from = 0; from < x.Length; from += window)
        {
            var to = Math.Min(x.Length, from + window);
            var low = double.MaxValue;
            var high = double.MinValue;
            for (var i = from; i < to; i++)
            {
                low = Math.Min(low, x[i]);
                high = Math.Max(high, x[i]);
            }
            if ((high - low) / 2 < threshold)
            {
                Array.Fill(silent, true, from, to - from);
            }
        }
        return silent;
    }

    private static List<AudioHiccup> Clicks(Blocks fit, bool[] touched, int block, double level, int rate)
    {
        // The leftover's own noise, from the blocks' RMS (the median, so the clicks themselves do not raise it): a click
        // stands far above it, and above a tenth of the tone.
        var rms = fit.Leftover.Where((_, b) => !touched[b]).Select(energy => Math.Sqrt(energy / block)).ToArray();
        if (rms.Length == 0)
        {
            return [];
        }
        var threshold = Math.Max(level * SilenceRatio, 10 * Percentile(rms, 0.5));
        var merge = Math.Max(1, (int)Math.Round(ClickMergeSeconds * rate));
        var residual = fit.Residual;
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

    // A lost or repeated buffer leaves the tone running at another phase. A jump on a block's edge shows between two
    // blocks; one inside a block shows between the blocks on either side. Either is a click, unless one is already there.
    private static IEnumerable<AudioHiccup> PhaseJumps(Blocks fit, bool[] touched, List<AudioHiccup> clicks, double level, int block, int rate,
        double phaseRate)
    {
        var blockSeconds = (double)block / rate;
        var near = TimeSpan.FromSeconds(2 * BlockSeconds);
        var found = clicks.Select(click => click.At).ToList();
        bool Steady(int b) => b >= 0 && b < fit.Phase.Length && !touched[b] && fit.Amplitude[b] >= level / 2;
        double Jump(int a, int b) => Math.Abs(Math.IEEERemainder(fit.Phase[b] - fit.Phase[a] - (phaseRate * (b - a) * blockSeconds), 2 * Math.PI));
        for (var b = 1; b < fit.Phase.Length; b++)
        {
            double? jump = Steady(b - 1) && Steady(b) && Jump(b - 1, b) > PhaseJumpRadians ? Jump(b - 1, b)
                : Steady(b - 1) && Steady(b + 1) && Jump(b - 1, b + 1) > PhaseJumpRadians ? Jump(b - 1, b + 1)
                : null;
            var at = Time(b * block, rate);
            if (jump is { } radians && !found.Any(other => (other - at).Duration() <= near))
            {
                found.Add(at);
                // The step in the waveform a jump makes, at most: 2 sin(jump / 2) of the tone's level.
                yield return new AudioHiccup(AudioHiccupKind.Click, at, TimeSpan.Zero, 20 * Math.Log10(2 * Math.Sin(radians / 2)));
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

    // THD+N over the run, and the whole seconds of the tone well above its typical second and above the floor (those
    // with a dropout or click are left out). Seconds are counted from the tone's start, as the other hiccups are timed.
    private static (double? Overall, List<AudioHiccup> Seconds) Distortion(Blocks fit, bool[] touched, HashSet<int> clickBlocks,
        int block, int rate, int settle)
    {
        double noise = 0, signal = 0;
        var seconds = new Dictionary<int, (double Noise, double Signal, int Blocks, bool Clean)>();
        var perSecond = rate / block;
        for (var b = 0; b < fit.Signal.Length; b++)
        {
            var second = ((b * block) + settle) / rate;
            var sum = seconds.GetValueOrDefault(second, (0, 0, 0, true));
            if (!touched[b] && !clickBlocks.Contains(b))
            {
                noise += fit.Leftover[b];
                signal += fit.Signal[b];
                seconds[second] = (sum.Noise + fit.Leftover[b], sum.Signal + fit.Signal[b], sum.Blocks + 1, sum.Clean);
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
        // Only clean seconds with most of their blocks are compared: a part second at either end is too short.
        var judged = seconds.Where(each => each.Value.Clean && each.Value.Blocks > perSecond / 2 && each.Value.Signal > 0)
            .Select(each => (Second: each.Key, Db: Db(each.Value.Noise, each.Value.Signal))).ToList();
        if (judged.Count < 3)
        {
            return (overall, []);
        }
        var typical = Percentile([.. judged.Select(second => second.Db)], 0.5);
        return (overall, [.. judged.Where(second => second.Db >= typical + DistortionRiseDb && second.Db >= DistortionFloorDb)
            .Select(second => new AudioHiccup(AudioHiccupKind.Distortion, TimeSpan.FromSeconds(second.Second), TimeSpan.FromSeconds(1), second.Db))]);
    }

    // How fast the tone's phase moves from the drift, in radians per second: first over 0.1 s, which tells up to
    // ±4000 ppm apart, then over 1 s with that as a guide, for precision. Medians, so a dropout's or lost buffer's jump is
    // ignored. A tone ε higher, A cos(ω(1+ε)t − φ0), fits as A cos(ωt − φ) with φ = φ0 − ωεt: its phase falls over time.
    private static double? PhaseRate(Blocks fit, bool[] touched, double level, int block, int rate)
    {
        var seconds = (double)block / rate;
        var coarse = Slope(fit, touched, level, Math.Max(1, (int)Math.Round(0.1 / seconds)), seconds, 0);
        return coarse is { } guide ? Slope(fit, touched, level, Math.Max(1, (int)Math.Round(1 / seconds)), seconds, guide) ?? guide : null;
    }

    // The median rate of the tone's phase in radians per second, over steps of span blocks, unwrapped around the guide.
    private static double? Slope(Blocks fit, bool[] touched, double level, int span, double blockSeconds, double guide)
    {
        var steps = new List<double>();
        var time = span * blockSeconds;
        for (var b = 0; b + span < fit.Phase.Length; b++)
        {
            if (touched[b] || touched[b + span] || fit.Amplitude[b] < level / 2 || fit.Amplitude[b + span] < level / 2)
            {
                continue;
            }
            var expected = guide * time;
            var step = expected + Math.IEEERemainder(fit.Phase[b + span] - fit.Phase[b] - expected, 2 * Math.PI);
            steps.Add(step / time);
        }
        return steps.Count == 0 ? null : Percentile([.. steps], 0.5);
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

    // The value below which this share of the values lie (0.5 the median); 0 for none.
    private static double Percentile(double[] values, double share)
    {
        if (values.Length == 0)
        {
            return 0;
        }
        var sorted = values.Order().ToArray();
        var at = share * (sorted.Length - 1);
        var below = (int)Math.Floor(at);
        var above = Math.Min(sorted.Length - 1, below + 1);
        return sorted[below] + ((at - below) * (sorted[above] - sorted[below]));
    }

    private static double Db(double noise, double signal) => 10 * Math.Log10(Math.Max(noise, 1e-20) / signal);

    private static TimeSpan Time(int samples, int rate) => TimeSpan.FromSeconds((double)samples / rate);
}
