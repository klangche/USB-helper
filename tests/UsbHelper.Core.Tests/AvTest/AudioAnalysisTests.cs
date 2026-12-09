using UsbHelper.Core.AvTest;

namespace UsbHelper.Core.Tests.AvTest;

/// <summary>Audio glitches and artifacts from a recording of the test tone (#606), with synthetic recordings.</summary>
public class AudioAnalysisTests
{
    private const int Rate = 16_000;
    private static readonly TestTone Tone = new(Rate, 4);

    // When the steady tone starts in a recording made with this delay.
    private static int ToneAt(double delay) => (int)Math.Round((delay + TestTone.ToneStart) * Rate);

    /// <summary>
    /// A recording of the tone after <paramref name="delay"/> seconds, with the player's clock
    /// <paramref name="driftPpm"/> faster, a little noise, and room after it.
    /// </summary>
    private static float[] Record(double delay = 0.0125, double driftPpm = 0, double noise = 1e-4, Func<double, double>? gain = null,
        Func<double, double>? add = null)
    {
        var random = new Random(606);
        var samples = new float[ToneAt(delay) + (int)(Tone.Seconds * Rate) + Rate / 10];
        for (var n = 0; n < samples.Length; n++)
        {
            var t = (double)n / Rate;
            var toneTime = t - delay - TestTone.ToneStart;
            var value = Tone.ValueAt((t - delay) * (1 + (driftPpm * 1e-6))) * (gain?.Invoke(toneTime) ?? 1);
            value += add?.Invoke(toneTime) ?? 0;
            // Gaussian noise (Box–Muller).
            value += noise * Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());
            samples[n] = (float)value;
        }
        return samples;
    }

    [Fact]
    public void ACleanRecordingHasNoHiccupsAndItsDelayLevelAndDrift()
    {
        var result = AudioAnalysis.Analyze(Tone, Record());

        Assert.True(result.SignalFound);
        Assert.Empty(result.Hiccups);
        Assert.Equal(0.0125, result.Delay!.Value.TotalSeconds, tolerance: 1.0 / Rate);
        Assert.Equal(0, result.LevelDb!.Value, tolerance: 0.1);
        Assert.Equal(0, result.DriftPpm!.Value, tolerance: 1);
        Assert.True(result.ThdPlusNoiseDb < -60, $"THD+N {result.ThdPlusNoiseDb}");
    }

    [Fact]
    public void TheTestToneIsTheSignalThatIsPlayed()
    {
        var samples = Tone.Samples();

        Assert.Equal(Tone.Length, samples.Length);
        Assert.True(AudioAnalysis.Analyze(Tone, samples) is { SignalFound: true, Hiccups.Count: 0 });
    }

    [Fact]
    public void ADropoutIsFoundWithItsTimeAndLength()
    {
        var result = AudioAnalysis.Analyze(Tone, Record(gain: t => t is >= 2.0 and < 2.03 ? 0 : 1));

        var dropout = Assert.Single(result.Hiccups);
        Assert.Equal(AudioHiccupKind.Dropout, dropout.Kind);
        Assert.Equal(2.0, dropout.At.TotalSeconds, tolerance: 0.003);
        Assert.Equal(0.03, dropout.Length.TotalSeconds, tolerance: 0.004);
    }

    [Fact]
    public void AClickIsFoundWithItsTimeAndSize()
    {
        var at = ToneAt(0.0125) + (int)(1.5 * Rate);
        var recorded = Record();
        recorded[at] += 0.4f;

        var result = AudioAnalysis.Analyze(Tone, recorded);

        var click = Assert.Single(result.Hiccups);
        Assert.Equal(AudioHiccupKind.Click, click.Kind);
        Assert.Equal(1.5, click.At.TotalSeconds, tolerance: 0.001);
        Assert.True(click.SizeDb > -3, $"size {click.SizeDb}");
    }

    [Theory]
    [InlineData(0)] // the lost buffer ends on a block's edge
    [InlineData(53)] // or inside a block
    public void ALostBufferIsAClickNotADropout(int offset)
    {
        // 37 samples skipped, as when a buffer is lost: the tone jumps in phase (by 0.3 of a period) but never goes silent.
        var recorded = Record().ToList();
        recorded.RemoveRange(ToneAt(0.0125) + (2 * Rate) + offset, 37);

        var result = AudioAnalysis.Analyze(Tone, [.. recorded]);

        Assert.Equal(0, result.Count(AudioHiccupKind.Dropout));
        var click = Assert.Single(result.Hiccups);
        Assert.Equal(AudioHiccupKind.Click, click.Kind);
        Assert.Equal(2.0, click.At.TotalSeconds, tolerance: 0.011);
    }

    [Fact]
    public void HarmonicDistortionShowsInTheThdPlusNoise()
    {
        // A second harmonic at 1/50 of the tone: −34 dB.
        var result = AudioAnalysis.Analyze(Tone, Record(add: t => t >= 0 ? 0.01 * Math.Cos(2 * Math.PI * 2 * TestTone.Frequency * t) : 0));

        Assert.Equal(-34, result.ThdPlusNoiseDb!.Value, tolerance: 1);
        Assert.Empty(result.Hiccups);
    }

    [Fact]
    public void ASecondOfDistortionIsAHiccup()
    {
        var result = AudioAnalysis.Analyze(Tone, Record(add: t => t is >= 2 and < 3 ? 0.03 * Math.Cos(2 * Math.PI * 3 * TestTone.Frequency * t) : 0));

        var distortion = Assert.Single(result.Hiccups);
        Assert.Equal(AudioHiccupKind.Distortion, distortion.Kind);
        Assert.Equal(TimeSpan.FromSeconds(2), distortion.At);
        Assert.Equal(-24, distortion.SizeDb!.Value, tolerance: 1);
    }

    [Fact]
    public void ALevelDropIsFoundWithHowLowItWent()
    {
        // Half the level (−6 dB) from 1.0 to 1.5 s, faded over 20 ms each way as a volume change would be.
        static double Gain(double t) => t < 1.0 || t >= 1.52 ? 1 : t < 1.02 ? 1 - (25 * (t - 1.0)) : t < 1.5 ? 0.5 : 0.5 + (25 * (t - 1.5));

        var result = AudioAnalysis.Analyze(Tone, Record(gain: Gain));

        var drop = Assert.Single(result.Hiccups);
        Assert.Equal(AudioHiccupKind.LevelDrop, drop.Kind);
        Assert.Equal(1.0, drop.At.TotalSeconds, tolerance: 0.03);
        Assert.Equal(0.5, drop.Length.TotalSeconds, tolerance: 0.04);
        Assert.Equal(-6, drop.SizeDb!.Value, tolerance: 0.5);
    }

    [Fact]
    public void TheRoundTripDelayIsMeasured()
    {
        var result = AudioAnalysis.Analyze(Tone, Record(delay: 0.3));

        Assert.Equal(0.3, result.Delay!.Value.TotalSeconds, tolerance: 1.0 / Rate);
        Assert.Empty(result.Hiccups);
    }

    [Theory]
    [InlineData(50)]
    [InlineData(-120)]
    public void DriftBetweenTheClocksIsMeasured(double ppm)
    {
        var result = AudioAnalysis.Analyze(Tone, Record(driftPpm: ppm));

        Assert.Equal(ppm, result.DriftPpm!.Value, tolerance: 1);
        Assert.Empty(result.Hiccups);
    }

    [Fact]
    public void AQuieterInputGivesItsLevel()
    {
        var result = AudioAnalysis.Analyze(Tone, Record(gain: _ => 0.25));

        Assert.Equal(-12, result.LevelDb!.Value, tolerance: 0.1);
        Assert.Empty(result.Hiccups);
    }

    [Fact]
    public void NoTestSignalIsNotFound()
    {
        var random = new Random(1);
        var noise = Enumerable.Range(0, Tone.Length + Rate).Select(_ => (float)(0.01 * (random.NextDouble() - 0.5))).ToArray();

        Assert.Same(AudioResult.NotFound, AudioAnalysis.Analyze(Tone, noise));
        Assert.Same(AudioResult.NotFound, AudioAnalysis.Analyze(Tone, new float[Tone.Length]));
        Assert.Same(AudioResult.NotFound, AudioAnalysis.Analyze(Tone, []));
    }

    // #697: realistic faults at 48 kHz, as the review probed them.
    private const int Rate48 = 48_000;
    private static readonly TestTone Tone48 = new(Rate48, 3);

    private static float[] Record48(double delay = 0.01, double driftPpm = 0, double noise = 1e-4, double scale = 1, double dc = 0,
        Func<double, double>? gain = null, Func<double, double>? add = null, Func<double, double>? signal = null) =>
        RecordOf(Tone48, delay, driftPpm, noise, scale, dc, gain, add, signal);

    // The same at 16 kHz (fast), for what does not depend on the sample rate.
    private static float[] Record16(double delay = 0.01, double driftPpm = 0, double noise = 1e-4, double scale = 1, double dc = 0,
        Func<double, double>? gain = null, Func<double, double>? add = null, Func<double, double>? signal = null, TestTone? tone = null,
        double after = 0.1) =>
        RecordOf(tone ?? Tone, delay, driftPpm, noise, scale, dc, gain, add, signal, after);

    private static float[] RecordOf(TestTone tone, double delay, double driftPpm, double noise, double scale, double dc,
        Func<double, double>? gain, Func<double, double>? add, Func<double, double>? signal, double after = 0.1)
    {
        var random = new Random(697);
        var rate = tone.SampleRate;
        var samples = new float[(int)Math.Round((delay + TestTone.ToneStart + tone.Seconds + after) * rate)];
        for (var n = 0; n < samples.Length; n++)
        {
            var t = (double)n / rate;
            var toneTime = t - delay - TestTone.ToneStart;
            var played = signal ?? (time => tone.ValueAt(time));
            var value = scale * played((t - delay) * (1 + (driftPpm * 1e-6))) * (gain?.Invoke(toneTime) ?? 1);
            value += (add?.Invoke(toneTime) ?? 0) + dc;
            value += noise * Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());
            samples[n] = (float)value;
        }
        return samples;
    }

    private static int ToneAt48(double delay, double toneSeconds) => (int)Math.Round((delay + TestTone.ToneStart + toneSeconds) * Rate48);

    [Theory]
    [InlineData(48)] // one 1 ms USB frame
    [InlineData(96)] // 2 ms
    [InlineData(240)] // 5 ms
    [InlineData(480)] // one 10 ms buffer
    [InlineData(960)] // 20 ms
    public void ALostUsbFrameOrBufferIsAClick(int lost)
    {
        foreach (var inside in new[] { 0, 42, 123 })
        {
            var recorded = Record48().ToList();
            recorded.RemoveRange(ToneAt48(0.01, 1.5) + inside, lost);

            var result = AudioAnalysis.Analyze(Tone48, [.. recorded]);

            var click = Assert.Single(result.Hiccups);
            Assert.Equal(AudioHiccupKind.Click, click.Kind);
            Assert.Equal(1.5, click.At.TotalSeconds, tolerance: 0.02);
        }
    }

    [Fact]
    public void ASignalThatStopsEarlyIsOneDropoutToTheEnd()
    {
        // Unplugged at 30 % of the run: the level must still be the tone's, not the silence's.
        var result = AudioAnalysis.Analyze(Tone, Record16(gain: t => t < 1.2 ? 1 : 0));

        var dropout = Assert.Single(result.Hiccups);
        Assert.Equal(AudioHiccupKind.Dropout, dropout.Kind);
        Assert.Equal(1.2, dropout.At.TotalSeconds, tolerance: 0.003);
        Assert.Equal(0, result.LevelDb!.Value, tolerance: 0.2);
    }

    [Fact]
    public void ARecordingCutShortEndsInADropout()
    {
        var recorded = Record16()[..(int)Math.Round((0.01 + TestTone.ToneStart + 2.0) * Rate)];

        var result = AudioAnalysis.Analyze(Tone, recorded);

        var dropout = Assert.Single(result.Hiccups);
        Assert.Equal(AudioHiccupKind.Dropout, dropout.Kind);
        Assert.Equal(2.0, dropout.At.TotalSeconds, tolerance: 0.003);
        Assert.Equal(2.0, dropout.Length.TotalSeconds, tolerance: 0.003);
    }

    [Fact]
    public void AnInvertedSignalIsFoundAndClean()
    {
        var result = AudioAnalysis.Analyze(Tone, Record16(scale: -1));

        Assert.True(result.SignalFound);
        Assert.Empty(result.Hiccups);
        Assert.Equal(0, result.LevelDb!.Value, tolerance: 0.1);
    }

    [Fact]
    public void ADcOffsetIsNeitherNoiseNorHidesADropout()
    {
        var clean = AudioAnalysis.Analyze(Tone, Record16(dc: 0.01));
        Assert.True(clean.ThdPlusNoiseDb < -60, $"THD+N {clean.ThdPlusNoiseDb}");
        Assert.Empty(clean.Hiccups);

        // A quiet input (−40 dB) with an offset of a tenth of its level, and a 30 ms dropout.
        var quiet = AudioAnalysis.Analyze(Tone, Record16(scale: 0.01, dc: 0.002, noise: 1e-6, gain: t => t is >= 1.0 and < 1.03 ? 0 : 1));
        var dropout = Assert.Single(quiet.Hiccups);
        Assert.Equal(AudioHiccupKind.Dropout, dropout.Kind);
        Assert.Equal(1.0, dropout.At.TotalSeconds, tolerance: 0.003);
    }

    [Theory]
    [InlineData(1000)]
    [InlineData(-2500)]
    public void ALargeDriftIsMeasured(double ppm)
    {
        var result = AudioAnalysis.Analyze(Tone, Record16(driftPpm: ppm));

        Assert.Equal(ppm, result.DriftPpm!.Value, tolerance: 1);
        Assert.Empty(result.Hiccups);
    }

    [Fact]
    public void RoomEchoAtTheStartIsNoClick()
    {
        // A speaker and a microphone in a room: the tone and two echoes, 50 and 150 ms later.
        double Room(double t) => Tone.ValueAt(t) + (0.3 * Tone.ValueAt(t - 0.05)) + (0.1 * Tone.ValueAt(t - 0.15));

        var result = AudioAnalysis.Analyze(Tone, Record16(signal: Room));

        Assert.True(result.SignalFound);
        Assert.Empty(result.Hiccups);
    }

    [Fact]
    public void AVoiceInAQuietRoomIsNoDistortion()
    {
        // A second of something at −45 dB against the tone: 35 dB above a very clean run, but under the floor.
        var result = AudioAnalysis.Analyze(Tone, Record16(noise: 1e-6,
            add: t => t is >= 1 and < 2 ? 0.003 * Math.Sin(2 * Math.PI * 300 * t) : 0));

        Assert.DoesNotContain(result.Hiccups, hiccup => hiccup.Kind == AudioHiccupKind.Distortion);
    }

    [Fact]
    public void ALongRunWithDriftEndsCleanly()
    {
        // 2 minutes with the player's clock 200 ppm fast: the tone ends 24 ms early in the recording.
        var tone = new TestTone(Rate, 120);

        var result = AudioAnalysis.Analyze(tone, Record16(tone: tone, driftPpm: 200));

        Assert.Empty(result.Hiccups);
        Assert.Equal(200, result.DriftPpm!.Value, tolerance: 1);
    }

    [Fact]
    public void LostAudioAddingUpNearTheEndIsOnlyItsClicks()
    {
        // Three losses, 25 ms in all: three clicks, and no dropout where the tone now ends early.
        var recorded = Record16().ToList();
        foreach (var at in new[] { 3.0, 2.0, 1.0 })
        {
            recorded.RemoveRange((int)Math.Round((0.01 + TestTone.ToneStart + at) * Rate), at == 1.0 ? 160 : 120);
        }

        var result = AudioAnalysis.Analyze(Tone, [.. recorded]);

        Assert.Equal(3, result.Count(AudioHiccupKind.Click));
        Assert.Equal(3, result.Hiccups.Count);
    }

    [Fact]
    public void ARecordingThatStopsWithPlaybackHasNoDropout()
    {
        // The recorder stops the moment the player does, 150 ms of round trip before the tone ends in it.
        var recorded = Record16(delay: 0.15)[..Tone.Length];

        var result = AudioAnalysis.Analyze(Tone, recorded);

        Assert.Empty(result.Hiccups);
    }

    [Fact]
    public void ASlowLevelWobbleIsNoLevelDrop()
    {
        // ±1.6 dB over the run, as a microphone's automatic gain or someone moving in the room.
        var result = AudioAnalysis.Analyze(Tone, Record16(gain: t => Math.Pow(10, 1.6 * Math.Sin(2 * Math.PI * t / 1.5) / 20)));

        Assert.Empty(result.Hiccups);
        Assert.Equal(0, result.LevelDb!.Value, tolerance: 0.3);
    }
}
