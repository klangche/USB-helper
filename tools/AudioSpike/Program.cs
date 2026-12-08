// Audio spike (#605): plays the audio test tone on one device, records it on another and prints the analysis.
// A test tool, never shipped. See README.md.
using System.Globalization;
using SoundFlow.Abstracts;
using SoundFlow.Backends.MiniAudio;
using SoundFlow.Backends.MiniAudio.Devices;
using SoundFlow.Enums;
using SoundFlow.Structs;
using UsbHelper.Core.AvTest;

using var engine = new MiniAudioEngine();
engine.UpdateAudioDevicesInfo();
if (args.Length < 2)
{
    List("Outputs", engine.PlaybackDevices);
    List("Inputs", engine.CaptureDevices);
    Console.WriteLine("Run: dotnet run --project tools/AudioSpike -- <output#> <input#> [seconds=10] [rate=48000]");
    return 0;
}

var output = engine.PlaybackDevices[int.Parse(args[0], CultureInfo.InvariantCulture)];
var input = engine.CaptureDevices[int.Parse(args[1], CultureInfo.InvariantCulture)];
var seconds = args.Length > 2 ? double.Parse(args[2], CultureInfo.InvariantCulture) : 10;
var rate = args.Length > 3 ? int.Parse(args[3], CultureInfo.InvariantCulture) : 48000;
var tone = new TestTone(rate, seconds);
var format = new AudioFormat { Format = SampleFormat.F32, Channels = 1, SampleRate = rate };
var config = new MiniAudioDeviceConfig { PeriodSizeInMilliseconds = 10 };

// SPIKE_GLITCH=1 loses 10 ms of the tone at 3 s on purpose, to see that the test catches it
// (only when the tone lasts longer than 3 s).
var skipAt = Environment.GetEnvironmentVariable("SPIKE_GLITCH") == "1" ? (int)((TestTone.ToneStart + 3) * rate) : -1;

var recorded = new List<float>(tone.Length + (3 * rate));
using var capture = engine.InitializeCaptureDevice(input, format, config);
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
using var playback = engine.InitializePlaybackDevice(output, format, config);
using var player = new TonePlayer(engine, format, tone.Samples(), skipAt, rate / 100);
playback.MasterMixer.AddComponent(player);

Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Playing on {output.Name}, recording on {input.Name}: {seconds} s at {rate} Hz"));
capture.Start();
Thread.Sleep(200);
playback.Start();
while (!player.Done)
{
    Thread.Sleep(50);
}
Thread.Sleep(AudioAnalysis.LongestDelay);
playback.Stop();
capture.Stop();

float[] recording;
lock (recorded)
{
    recording = [.. recorded];
}
var result = AudioAnalysis.Analyze(tone, recording);
if (!result.SignalFound)
{
    Console.WriteLine("Test signal not found. Check the cable or headset, the volume and the device numbers.");
    return 1;
}
Console.WriteLine(string.Create(
    CultureInfo.InvariantCulture,
    $"Level {result.LevelDb:F1} dB, delay {result.Delay?.TotalMilliseconds:F1} ms, drift {result.DriftPpm:F0} ppm, THD+N {result.ThdPlusNoiseDb:F1} dB"));
foreach (var kind in Enum.GetValues<AudioHiccupKind>())
{
    Console.WriteLine($"  {kind}: {result.Count(kind)}");
}
foreach (var hiccup in result.Hiccups)
{
    var size = hiccup.SizeDb is { } db ? string.Create(CultureInfo.InvariantCulture, $" ({db:F1} dB)") : "";
    Console.WriteLine(string.Create(
        CultureInfo.InvariantCulture,
        $"  {hiccup.Kind} at {hiccup.At.TotalSeconds:F3} s for {hiccup.Length.TotalMilliseconds:F1} ms{size}"));
}
return 0;

static void List(string title, DeviceInfo[] devices)
{
    Console.WriteLine($"{title}:");
    for (var i = 0; i < devices.Length; i++)
    {
        Console.WriteLine($"  {i}: {devices[i].Name}{(devices[i].IsDefault ? " (default)" : "")}");
    }
}

/// <summary>Plays the test signal once, the same on every channel; silence after it.</summary>
internal sealed class TonePlayer(AudioEngine engine, AudioFormat format, float[] samples, int skipAt, int skip)
    : SoundComponent(engine, format)
{
    private int next;

    public bool Done => Volatile.Read(ref next) >= samples.Length;

    protected override void GenerateAudio(Span<float> buffer, int channels)
    {
        for (var frame = 0; frame < buffer.Length / channels; frame++)
        {
            var value = next < samples.Length ? samples[next] : 0f;
            buffer.Slice(frame * channels, channels).Fill(value);
            if (next < samples.Length)
            {
                next = next + 1 == skipAt ? next + 1 + skip : next + 1;
            }
        }
    }
}
