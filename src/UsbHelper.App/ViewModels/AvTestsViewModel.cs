using System.Collections.ObjectModel;
using System.Globalization;
using UsbHelper.App.AvTest;
using UsbHelper.App.Resources;
using UsbHelper.Core.AvTest;

namespace UsbHelper.App.ViewModels;

/// <summary>
/// The microphone and speaker tests of the Tests tab (#872): a tick and a device picker each. The microphone records a
/// few seconds and shows level, clipping and silence; the speaker plays the test tone. Facts only, the same on Windows
/// and macOS. The audio calls are given in, so tests need no sound card.
/// </summary>
public sealed class AvTestsViewModel : ObservableObject
{
    /// <summary>How long the microphone records.</summary>
    public const double MicrophoneSeconds = 5;

    /// <summary>How long the speaker plays.</summary>
    public const double SpeakerSeconds = 3;

    private readonly Func<(IReadOnlyList<AudioDevice> Inputs, IReadOnlyList<AudioDevice> Outputs)> list;
    private readonly Func<AudioDevice, double, CancellationToken, Task<MicrophoneResult>> record;
    private readonly Func<AudioDevice, double, CancellationToken, Task> play;
    private bool microphone;
    private bool speaker;
    private AudioDevice? input;
    private AudioDevice? output;
    private string microphoneText = "";
    private string speakerText = "";

    public AvTestsViewModel()
        : this(AudioDevices.List, AudioDevices.RecordAsync, AudioDevices.PlayToneAsync)
    {
    }

    public AvTestsViewModel(
        Func<(IReadOnlyList<AudioDevice> Inputs, IReadOnlyList<AudioDevice> Outputs)> list,
        Func<AudioDevice, double, CancellationToken, Task<MicrophoneResult>> record,
        Func<AudioDevice, double, CancellationToken, Task> play)
    {
        this.list = list;
        this.record = record;
        this.play = play;
    }

    /// <summary>Called when a tick changes, so Start can follow; set by the Tests view model.</summary>
    public Action? Changed { get; set; }

    public ObservableCollection<AudioDevice> Inputs { get; } = [];

    public ObservableCollection<AudioDevice> Outputs { get; } = [];

    public bool Microphone
    {
        get => microphone;
        set
        {
            if (SetField(ref microphone, value))
            {
                Changed?.Invoke();
            }
        }
    }

    public bool Speaker
    {
        get => speaker;
        set
        {
            if (SetField(ref speaker, value))
            {
                Changed?.Invoke();
            }
        }
    }

    public AudioDevice? Input
    {
        get => input;
        set => SetField(ref input, value);
    }

    public AudioDevice? Output
    {
        get => output;
        set => SetField(ref output, value);
    }

    /// <summary>Anything audio is ticked.</summary>
    public bool AnyTicked => microphone || speaker;

    /// <summary>The microphone's result, or why there is none; empty before a run.</summary>
    public string MicrophoneText
    {
        get => microphoneText;
        private set
        {
            if (SetField(ref microphoneText, value))
            {
                OnPropertyChanged(nameof(ShowsMicrophone));
                OnPropertyChanged(nameof(AnyShown));
            }
        }
    }

    public bool ShowsMicrophone => microphoneText.Length > 0;

    public string SpeakerText
    {
        get => speakerText;
        private set
        {
            if (SetField(ref speakerText, value))
            {
                OnPropertyChanged(nameof(ShowsSpeaker));
                OnPropertyChanged(nameof(AnyShown));
            }
        }
    }

    public bool ShowsSpeaker => speakerText.Length > 0;

    /// <summary>Either result has something to show.</summary>
    public bool AnyShown => ShowsMicrophone || ShowsSpeaker;

    /// <summary>Reads the inputs and outputs the system has now into the pickers, keeping a choice that is still there.</summary>
    public void Refresh()
    {
        var (inputs, outputs) = list();
        Fill(Inputs, inputs, input, chosen => Input = chosen);
        Fill(Outputs, outputs, output, chosen => Output = chosen);
    }

    private static void Fill(ObservableCollection<AudioDevice> target, IReadOnlyList<AudioDevice> found, AudioDevice? current, Action<AudioDevice?> choose)
    {
        target.Clear();
        foreach (var device in found)
        {
            target.Add(device);
        }
        choose(found.FirstOrDefault(device => device.Name == current?.Name) ?? found.FirstOrDefault(device => device.IsDefault) ?? found.FirstOrDefault());
    }

    /// <summary>Runs the ticked tests one after the other; each line it would log goes to <paramref name="note"/>.</summary>
    public async Task RunAsync(Action<string> note, CancellationToken cancel)
    {
        MicrophoneText = "";
        SpeakerText = "";
        Refresh();
        if (microphone)
        {
            await RunMicrophone(note, cancel);
        }
        if (speaker && !cancel.IsCancellationRequested)
        {
            await RunSpeaker(note, cancel);
        }
    }

    private async Task RunMicrophone(Action<string> note, CancellationToken cancel)
    {
        if (Input is not { } device)
        {
            MicrophoneText = Strings.TestsNoMicrophone;
            note(MicrophoneText);
            return;
        }
        note(string.Format(CultureInfo.CurrentCulture, Strings.TestsLogRecording, device.Name));
        try
        {
            var result = await record(device, MicrophoneSeconds, cancel);
            MicrophoneText = Describe(device, result);
            note(MicrophoneText);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            MicrophoneText = string.Format(CultureInfo.CurrentCulture, Strings.TestsAudioFailed, device.Name, ex.Message);
            note(MicrophoneText);
        }
    }

    private async Task RunSpeaker(Action<string> note, CancellationToken cancel)
    {
        if (Output is not { } device)
        {
            SpeakerText = Strings.TestsNoSpeaker;
            note(SpeakerText);
            return;
        }
        note(string.Format(CultureInfo.CurrentCulture, Strings.TestsLogPlaying, device.Name));
        try
        {
            await play(device, SpeakerSeconds, cancel);
            SpeakerText = string.Format(CultureInfo.CurrentCulture, Strings.TestsSpeakerPlayed, device.Name, TestTone.Frequency, SpeakerSeconds);
            note(SpeakerText);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            SpeakerText = string.Format(CultureInfo.CurrentCulture, Strings.TestsAudioFailed, device.Name, ex.Message);
            note(SpeakerText);
        }
    }

    /// <summary>"Jabra: 5.0 s at 48 kHz, peak −6.1 dBFS, average −21.4 dBFS, 0 clipped." or the silence note.</summary>
    public static string Describe(AudioDevice device, MicrophoneResult result)
    {
        if (result.IsSilent)
        {
            return string.Format(CultureInfo.CurrentCulture, Strings.TestsMicrophoneSilent, device.Name, result.Seconds);
        }
        return string.Format(
            CultureInfo.CurrentCulture,
            Strings.TestsMicrophoneResult,
            device.Name,
            result.Seconds,
            AudioDevices.SampleRate / 1000,
            result.PeakDb,
            result.RmsDb,
            result.ClippedSamples,
            result.SilentSeconds);
    }
}
