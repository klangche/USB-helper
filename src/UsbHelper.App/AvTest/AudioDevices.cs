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

    // Two channels for what the person hears and sees on the meters: left and right (#918).
    private static readonly AudioFormat Stereo = new() { Format = SampleFormat.F32, Channels = 2, SampleRate = SampleRate };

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
    public static async Task<AudioRecording> RecordAsync(AudioDevice input, double seconds, Action<double, double>? level, CancellationToken cancel)
    {
        await AllowMicrophone();
        using var engine = new MiniAudioEngine();
        engine.UpdateAudioDevicesInfo();
        var recorded = new List<float>((int)(seconds * SampleRate));
        using var capture = engine.InitializeCaptureDevice(input.Info, Stereo, new MiniAudioDeviceConfig { PeriodSizeInMilliseconds = 10 });
        capture.OnAudioProcessed += (samples, _) =>
        {
            // Left and right come interleaved; the recording and its analysis are the two mixed to one channel.
            float left = 0, right = 0;
            lock (recorded)
            {
                for (var i = 0; i + 1 < samples.Length; i += 2)
                {
                    recorded.Add((samples[i] + samples[i + 1]) / 2);
                    left = Math.Max(left, Math.Abs(samples[i]));
                    right = Math.Max(right, Math.Abs(samples[i + 1]));
                }
            }
            // The live meters: the loudest sample of each channel in this buffer, in dBFS.
            level?.Invoke(Db(left), Db(right));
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

    /// <summary>Listens to the input and reports its levels until cancelled, keeping nothing: the live bars while the microphone is ticked (#959).</summary>
    public static async Task MonitorAsync(AudioDevice input, Action<double, double> level, CancellationToken cancel)
    {
        await AllowMicrophone();
        using var engine = new MiniAudioEngine();
        engine.UpdateAudioDevicesInfo();
        using var capture = engine.InitializeCaptureDevice(input.Info, Stereo, new MiniAudioDeviceConfig { PeriodSizeInMilliseconds = 10 });
        capture.OnAudioProcessed += (samples, _) =>
        {
            float left = 0, right = 0;
            for (var i = 0; i + 1 < samples.Length; i += 2)
            {
                left = Math.Max(left, Math.Abs(samples[i]));
                right = Math.Max(right, Math.Abs(samples[i + 1]));
            }
            level(Db(left), Db(right));
        };
        capture.Start();
        try
        {
            await Task.Delay(Timeout.Infinite, cancel);
        }
        finally
        {
            capture.Stop();
        }
    }

    /// <summary>
    /// Listens to everything the computer plays and reports its levels until cancelled, keeping nothing: the speaker bars.
    /// Windows listens to the default output with WASAPI loopback, the Mac with a Core Audio tap, both of the sound mixed
    /// for the default output, whatever app plays it (#959).
    /// </summary>
    public static async Task ListenToOutputAsync(Action<double, double> level, CancellationToken cancel)
    {
        if (OperatingSystem.IsMacOS())
        {
            await UsbHelper.Detection.MacOS.MacSystemAudioTap.ListenAsync((left, right) => level(Db(left), Db(right)), cancel);
            return;
        }
        using var engine = new MiniAudioEngine();
        engine.UpdateAudioDevicesInfo();
        using var capture = engine.InitializeLoopbackDevice(Stereo, new MiniAudioDeviceConfig { PeriodSizeInMilliseconds = 10 });
        capture.OnAudioProcessed += (samples, _) =>
        {
            float left = 0, right = 0;
            for (var i = 0; i + 1 < samples.Length; i += 2)
            {
                left = Math.Max(left, Math.Abs(samples[i]));
                right = Math.Max(right, Math.Abs(samples[i + 1]));
            }
            level(Db(left), Db(right));
        };
        capture.Start();
        try
        {
            await Task.Delay(Timeout.Infinite, cancel);
        }
        finally
        {
            capture.Stop();
        }
    }

    /// <summary>Plays the recording on the output, or with none the test tone (<see cref="TestTone"/>) for <paramref name="seconds"/>.</summary>
    public static async Task PlayAsync(AudioDevice output, float[]? recording, double seconds, SpeakerChannel channel, Action<double, double>? level, CancellationToken cancel)
    {
        using var engine = new MiniAudioEngine();
        engine.UpdateAudioDevicesInfo();
        using var playback = engine.InitializePlaybackDevice(output.Info, Stereo, new MiniAudioDeviceConfig { PeriodSizeInMilliseconds = 10 });
        using var player = new TonePlayer(engine, Stereo, recording ?? ToneSamples(seconds), channel, level);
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

    private static double Db(float peak) => peak <= 0 ? double.NegativeInfinity : 20 * Math.Log10(peak);

    private static AudioDevice Wrap(DeviceInfo info) => new(info.Name, info.IsDefault, info);

    /// <summary>Plays the test signal once, on the left channel, the right, both, or left then right; silence after it.</summary>
    private sealed class TonePlayer(AudioEngine engine, AudioFormat format, float[] samples, SpeakerChannel channel, Action<double, double>? level = null) : SoundComponent(engine, format)
    {
        private int next;

        public bool Done => Volatile.Read(ref next) >= samples.Length;

        protected override void GenerateAudio(Span<float> buffer, int channels)
        {
            float left = 0, right = 0;
            for (var frame = 0; frame < buffer.Length / channels; frame++)
            {
                var value = next < samples.Length ? samples[next++] : 0f;
                var (gainLeft, gainRight) = SpeakerChannels.Gains(channel, samples.Length == 0 ? 1 : (double)next / samples.Length);
                var slot = buffer.Slice(frame * channels, channels);
                if (channels == 1)
                {
                    slot[0] = value;
                    left = Math.Max(left, Math.Abs(value));
                    right = left;
                    continue;
                }
                slot.Clear();
                slot[0] = value * gainLeft;
                slot[1] = value * gainRight;
                left = Math.Max(left, Math.Abs(slot[0]));
                right = Math.Max(right, Math.Abs(slot[1]));
            }
            // The live bars: the loudest sample of each channel in this buffer, in dBFS.
            level?.Invoke(Db(left), Db(right));
        }
    }
}
