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

    /// <summary>
    /// The inputs and outputs the system has now. Throws when the audio system cannot be read, so the caller can say so:
    /// an empty list means the system really lists none. Read on a thread-pool thread, which on Windows is not tied to the
    /// window's own COM apartment.
    /// </summary>
    public static (IReadOnlyList<AudioDevice> Inputs, IReadOnlyList<AudioDevice> Outputs) List() => Task.Run(ReadWhenChanged).GetAwaiter().GetResult();

#if WINDOWS
    private static readonly Lock ListGate = new();
    private static string? listedFor;
    private static (IReadOnlyList<AudioDevice>, IReadOnlyList<AudioDevice>) listed;
#endif

    // The lists are asked for every few seconds. On Windows a new audio engine each time can disturb a running camera, so
    // one is made only when the system's own list of audio devices, or its default, has changed.
    private static async Task<(IReadOnlyList<AudioDevice>, IReadOnlyList<AudioDevice>)> ReadWhenChanged()
    {
#if WINDOWS
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763))
        {
            var now = await WindowsAudioList();
            lock (ListGate)
            {
                if (now == null || now != listedFor)
                {
                    listed = Read();
                    listedFor = now;
                }
                return listed;
            }
        }
#endif
        await Task.CompletedTask;
        return Read();
    }

#if WINDOWS
    // Null when Windows cannot be asked: then the devices are read every time.
    [System.Runtime.Versioning.SupportedOSPlatform("windows10.0.17763.0")]
    private static async Task<string?> WindowsAudioList()
    {
        try
        {
            var parts = new List<string>
            {
                Windows.Media.Devices.MediaDevice.GetDefaultAudioCaptureId(Windows.Media.Devices.AudioDeviceRole.Default),
                Windows.Media.Devices.MediaDevice.GetDefaultAudioRenderId(Windows.Media.Devices.AudioDeviceRole.Default),
            };
            foreach (var kind in new[] { Windows.Devices.Enumeration.DeviceClass.AudioCapture, Windows.Devices.Enumeration.DeviceClass.AudioRender })
            {
                var found = await Windows.Devices.Enumeration.DeviceInformation.FindAllAsync(kind);
                parts.AddRange(found.Select(device => $"{device.Id}|{device.Name}|{device.IsEnabled}"));
            }
            return string.Join('\n', parts);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return null;
        }
    }
#endif

    private static (IReadOnlyList<AudioDevice>, IReadOnlyList<AudioDevice>) Read()
    {
        using var engine = new MiniAudioEngine();
        engine.UpdateAudioDevicesInfo();
        return ([.. engine.CaptureDevices.Select(Wrap).Where(device => !(OperatingSystem.IsLinux() && IsMonitor(device.Name)))],
            [.. engine.PlaybackDevices.Select(Wrap)]);
    }

    // Linux lists, as an input, a copy of what each output plays. It is no microphone, and Windows and macOS offer none.
    internal static bool IsMonitor(string name) => name.StartsWith("Monitor of ", StringComparison.Ordinal);

    /// <summary>Records <paramref name="seconds"/> from the input and measures it; the samples are kept for playback.</summary>
    public static async Task<AudioRecording> RecordAsync(AudioDevice input, double seconds, Action<double, double>? level, CancellationToken cancel)
    {
        await AllowMicrophone();
        using var engine = new MiniAudioEngine();
        engine.UpdateAudioDevicesInfo();
        var recorded = new List<float>((int)(seconds * SampleRate));
        using var capture = OpenMicrophone(engine, input);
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
        StartMicrophone(capture.Start, cancel);
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(seconds), cancel);
        }
        catch (OperationCanceledException)
        {
            // Stopped by the person: what was recorded so far is kept (the Record button plays it back).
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
        using var capture = OpenMicrophone(engine, input);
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
        StartMicrophone(capture.Start, cancel);
        try
        {
            await Task.Delay(Timeout.Infinite, cancel);
        }
        finally
        {
            capture.Stop();
        }
    }

    // The test sound repeated to fill the run, so the speaker keeps playing as long as the test does.
    internal static float[] Repeated(float[] samples, int length)
    {
        if (samples.Length == 0 || samples.Length >= length)
        {
            return samples;
        }
        var all = new float[length];
        for (var i = 0; i < length; i++)
        {
            all[i] = samples[i % samples.Length];
        }
        return all;
    }

    /// <summary>The music files built into the app (the music branch): resource names such as <c>music/usb-helper-tune.wav</c>.</summary>
    public static IReadOnlyList<string> Music { get; } = typeof(AudioDevices).Assembly.GetManifestResourceNames()
        .Where(name => name.StartsWith("music/", StringComparison.Ordinal)).Order().ToList();

    /// <summary>Playback fades in over this many seconds.</summary>
    public const double FadeInSeconds = 1;

    /// <summary>The music the speaker tests play, or null for the plain test tone; set from the Tests tab's dropdown.</summary>
    public static string? ChosenMusic { get; set; } = Music.Count > 0 ? Music[0] : null;

    /// <summary>Plays the recording on the output, or with none the test tone (<see cref="TestTone"/>) for <paramref name="seconds"/>.</summary>
    public static async Task PlayAsync(AudioDevice output, float[]? recording, double seconds, SpeakerChannel channel, Action<double, double>? level, CancellationToken cancel)
    {
        using var engine = new MiniAudioEngine();
        engine.UpdateAudioDevicesInfo();
        using var playback = engine.InitializePlaybackDevice(Current(engine.PlaybackDevices, output), Stereo, new MiniAudioDeviceConfig { PeriodSizeInMilliseconds = 10 });
        using var player = new TonePlayer(engine, Stereo, recording ?? Repeated(ToneSamples(seconds), (int)(seconds * SampleRate)), channel, level);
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
        using var stream = typeof(AudioDevices).Assembly.GetManifestResourceStream(ChosenMusic ?? "test-tone.wav");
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
    // A device's info points into the memory of the engine that listed it, and that engine is gone when the list returns, so
    // opening with it can fail with "NoDevice". The engine that opens the device lists it again and uses its own entry.
    private static DeviceInfo Current(IEnumerable<DeviceInfo> found, AudioDevice device)
    {
        foreach (var info in found)
        {
            if (info.Name == device.Name)
            {
                return info;
            }
        }
        throw new InvalidOperationException("the device is no longer connected");
    }

    private static async Task AllowMicrophone()
    {
        DeviceAccess.Require(DeviceAccess.Microphone);
        if (OperatingSystem.IsMacOS() && !await UsbHelper.Detection.MacOS.MacPermissions.RequestAsync(UsbHelper.Detection.MacOS.MacPermissions.Microphone))
        {
            throw new InvalidOperationException("the microphone is not allowed (System Settings, Privacy and Security, Microphone)");
        }
    }

    private static SoundFlow.Abstracts.Devices.AudioCaptureDevice OpenMicrophone(MiniAudioEngine engine, AudioDevice input)
    {
        try
        {
            return engine.InitializeCaptureDevice(Current(engine.CaptureDevices, input), Stereo, new MiniAudioDeviceConfig { PeriodSizeInMilliseconds = 10 });
        }
        catch (Exception ex) when (RefusedByWindows(ex))
        {
            throw DeviceAccess.Denied(DeviceAccess.Microphone);
        }
    }

    // Windows may have asked while the microphone opened: nothing is heard when it was let go in the meantime.
    private static void StartMicrophone(Action start, CancellationToken cancel)
    {
        if (cancel.IsCancellationRequested)
        {
            return;
        }
        try
        {
            start();
        }
        catch (Exception ex) when (RefusedByWindows(ex))
        {
            throw DeviceAccess.Denied(DeviceAccess.Microphone);
        }
    }

    // The audio library puts miniaudio's result name in its message.
    internal static bool RefusedByWindows(Exception ex) => OperatingSystem.IsWindows()
        && (ex is UnauthorizedAccessException || ex.Message.Contains("AccessDenied", StringComparison.Ordinal));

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
                // Every sound fades in (one second, at most a quarter of a short sound), so a run never starts with a hard blast.
                var fade = (float)Math.Min(1.0, next / (Math.Min(AudioDevices.FadeInSeconds, samples.Length / (double)SampleRate / 4) * SampleRate + 1));
                var value = next < samples.Length ? samples[next++] * fade : 0f;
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
