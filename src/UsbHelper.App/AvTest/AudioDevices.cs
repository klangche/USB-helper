using SoundFlow.Abstracts;
using SoundFlow.Backends.MiniAudio;
using SoundFlow.Backends.MiniAudio.Devices;
using SoundFlow.Enums;
using SoundFlow.Structs;
using UsbHelper.Core.AvTest;

namespace UsbHelper.App.AvTest;

/// <summary>An input or output the picker offers (#872).</summary>
public sealed record AudioDevice(string Name, bool IsDefault, DeviceInfo Info)
{
    public override string ToString() => IsDefault ? $"{Name} (default)" : Name;
}

/// <summary>A microphone recording: what it measured and the samples, so the speaker can play them back (#876).</summary>
public sealed record AudioRecording(MicrophoneResult Result, float[] Samples);

/// <summary>
/// Lists, records from and plays on audio devices with SoundFlow (miniaudio: WASAPI on Windows, Core Audio on macOS),
/// the one library for both systems chosen in #605 (#872). Each call opens and closes its own engine, so a device that
/// was unplugged never leaves a stale list.
/// </summary>
public static class AudioDevices
{
    /// <summary>The sample rate of both tests.</summary>
    public const int SampleRate = 48000;

    private static readonly AudioFormat Format = new() { Format = SampleFormat.F32, Channels = 1, SampleRate = SampleRate };

    /// <summary>The inputs and outputs the system has now; empty lists where the audio system cannot be opened.</summary>
    public static (IReadOnlyList<AudioDevice> Inputs, IReadOnlyList<AudioDevice> Outputs) List()
    {
        try
        {
            using var engine = new MiniAudioEngine();
            engine.UpdateAudioDevicesInfo();
            return ([.. engine.CaptureDevices.Select(Wrap)], [.. engine.PlaybackDevices.Select(Wrap)]);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return ([], []);
        }
    }

    /// <summary>Records <paramref name="seconds"/> from the input and measures it; the samples are kept for playback.</summary>
    public static async Task<AudioRecording> RecordAsync(AudioDevice input, double seconds, Action<double>? level, CancellationToken cancel)
    {
        await AllowMicrophone();
        using var engine = new MiniAudioEngine();
        engine.UpdateAudioDevicesInfo();
        var recorded = new List<float>((int)(seconds * SampleRate));
        using var capture = engine.InitializeCaptureDevice(input.Info, Format, new MiniAudioDeviceConfig { PeriodSizeInMilliseconds = 10 });
        capture.OnAudioProcessed += (samples, _) =>
        {
            var peak = 0f;
            lock (recorded)
            {
                foreach (var sample in samples)
                {
                    recorded.Add(sample);
                    peak = Math.Max(peak, Math.Abs(sample));
                }
            }
            // The live meter: the loudest sample of this buffer, in dBFS.
            level?.Invoke(peak <= 0 ? double.NegativeInfinity : 20 * Math.Log10(peak));
        };
        capture.Start();
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(seconds), cancel);
        }
        finally
        {
            capture.Stop();
        }
        lock (recorded)
        {
            float[] samples = [.. recorded];
            return new AudioRecording(MicrophoneAnalysis.Analyze(samples, SampleRate), samples);
        }
    }

    /// <summary>Plays the recording on the output, or with none the test tone (<see cref="TestTone"/>) for <paramref name="seconds"/>.</summary>
    public static async Task PlayAsync(AudioDevice output, float[]? recording, double seconds, Action<double>? level, CancellationToken cancel)
    {
        using var engine = new MiniAudioEngine();
        engine.UpdateAudioDevicesInfo();
        using var playback = engine.InitializePlaybackDevice(output.Info, Format, new MiniAudioDeviceConfig { PeriodSizeInMilliseconds = 10 });
        using var player = new TonePlayer(engine, Format, recording ?? ToneSamples(seconds), level);
        playback.MasterMixer.AddComponent(player);
        playback.Start();
        try
        {
            while (!player.Done)
            {
                await Task.Delay(50, cancel);
            }
        }
        finally
        {
            playback.Stop();
        }
    }

    /// <summary>
    /// Plays the test signal on the output while recording it on the input, then compares the two (#876): level, delay,
    /// drift, distortion and lost audio. It needs a way from the speaker to the microphone (a loopback cable, or a
    /// speakerphone in a quiet room); without one the result says the signal was not found.
    /// </summary>
    public static async Task<AudioResult> MeasureAsync(AudioDevice input, AudioDevice output, double seconds, CancellationToken cancel)
    {
        await AllowMicrophone();
        using var engine = new MiniAudioEngine();
        engine.UpdateAudioDevicesInfo();
        var tone = new TestTone(SampleRate, seconds);
        var recorded = new List<float>(tone.Length + (3 * SampleRate));
        var config = new MiniAudioDeviceConfig { PeriodSizeInMilliseconds = 10 };
        using var capture = engine.InitializeCaptureDevice(input.Info, Format, config);
        capture.OnAudioProcessed += (samples, _) =>
        {
            lock (recorded)
            {
                foreach (var sample in samples)
                {
                    recorded.Add(sample);
                }
            }
        };
        using var playback = engine.InitializePlaybackDevice(output.Info, Format, config);
        using var player = new TonePlayer(engine, Format, tone.Samples());
        playback.MasterMixer.AddComponent(player);
        // The recorder starts first and keeps going after the tone, so the whole round trip is in the recording.
        capture.Start();
        try
        {
            await Task.Delay(200, cancel);
            playback.Start();
            while (!player.Done)
            {
                await Task.Delay(50, cancel);
            }
            await Task.Delay(AudioAnalysis.LongestDelay, cancel);
        }
        finally
        {
            playback.Stop();
            capture.Stop();
        }
        lock (recorded)
        {
            return AudioAnalysis.Analyze(tone, [.. recorded]);
        }
    }

    /// <summary>
    /// The sound the Test tone plays: the file <c>Resources/test-tone.wav</c> when the app has one (a musical tone that
    /// drops in), else the steady 1141 Hz tone for <paramref name="seconds"/>.
    /// </summary>
    public static float[] ToneSamples(double seconds)
    {
        using var stream = typeof(AudioDevices).Assembly.GetManifestResourceStream("test-tone.wav");
        if (stream != null)
        {
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            if (WavReader.ReadMono(copy.ToArray(), SampleRate) is { Length: > 0 } music)
            {
                return music;
            }
        }
        return new TestTone(SampleRate, seconds).Samples();
    }

    // macOS shows its own prompt the first time (the text is in Info.plist); a refusal is a plain message.
    private static async Task AllowMicrophone()
    {
        if (OperatingSystem.IsMacOS() && !await UsbHelper.Detection.MacOS.MacPermissions.RequestAsync(UsbHelper.Detection.MacOS.MacPermissions.Microphone))
        {
            throw new InvalidOperationException("the microphone is not allowed (System Settings, Privacy and Security, Microphone)");
        }
    }

    private static AudioDevice Wrap(DeviceInfo info) => new(info.Name, info.IsDefault, info);

    /// <summary>Plays the test signal once, the same on every channel; silence after it.</summary>
    private sealed class TonePlayer(AudioEngine engine, AudioFormat format, float[] samples, Action<double>? level = null) : SoundComponent(engine, format)
    {
        private int next;

        public bool Done => Volatile.Read(ref next) >= samples.Length;

        protected override void GenerateAudio(Span<float> buffer, int channels)
        {
            var peak = 0f;
            for (var frame = 0; frame < buffer.Length / channels; frame++)
            {
                var value = next < samples.Length ? samples[next++] : 0f;
                peak = Math.Max(peak, Math.Abs(value));
                buffer.Slice(frame * channels, channels).Fill(value);
            }
            // The live bar: the loudest sample of this buffer, in dBFS.
            level?.Invoke(peak <= 0 ? double.NegativeInfinity : 20 * Math.Log10(peak));
        }
    }
}
