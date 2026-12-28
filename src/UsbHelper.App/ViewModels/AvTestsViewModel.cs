using System.Collections.ObjectModel;
using System.Globalization;
using UsbHelper.App.AvTest;
using UsbHelper.App.Resources;
using UsbHelper.Core.AvTest;
using UsbHelper.Core.Detection;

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

    /// <summary>A recording with no sound louder than this for <see cref="SilentSeconds"/> is stopped and thrown away: the microphone is only ever used for the voice recording the person starts, never to keep the room.</summary>
    public const double SilentBelowDb = -45;

    public const double SilentSeconds = 5;

    /// <summary>How long the speaker plays.</summary>
    public const double SpeakerSeconds = 3;

    private readonly Func<(IReadOnlyList<AudioDevice> Inputs, IReadOnlyList<AudioDevice> Outputs)> list;
    private readonly Func<AudioDevice, double, Action<double, double>?, CancellationToken, Task<AudioRecording>> record;
    private readonly Func<AudioDevice, float[]?, double, SpeakerChannel, Action<double, double>?, CancellationToken, Task> play;
    private readonly Func<Task<IReadOnlyList<CameraDevice>>> listCameras;
    private bool camera;
    private CameraDevice? chosenCamera;
    private CameraMode? chosenMode;
    private readonly Dictionary<string, CameraMode?> modes = [];
    private double micLevel;
    private double micRight;
    private double playLevel;
    private double playRight;
    private Avalonia.Media.Imaging.WriteableBitmap? preview;
    private readonly Func<CameraDevice, CameraMode?, double, Action<CameraPreview>?, CancellationToken, Task<CameraMeasurement>> measureCamera;
    private string cameraText = "";
    private bool microphone;
    private bool speaker;
    private SpeakerSource source = SpeakerSource.Tone;
    // Each view records and plays its own: nothing from one is used or shown in the other (#1294).
    private readonly Dictionary<string, float[]> recordings = [];
    private AudioDevice? input;
    private AudioDevice? output;
    private string microphoneText = "";
    private string speakerText = "";

    public AvTestsViewModel()
        : this(AudioDevices.List, AudioDevices.RecordAsync, AudioDevices.PlayAsync, CameraDevices.ListAsync)
    {
    }

    public AvTestsViewModel(
        Func<(IReadOnlyList<AudioDevice> Inputs, IReadOnlyList<AudioDevice> Outputs)> list,
        Func<AudioDevice, double, Action<double, double>?, CancellationToken, Task<AudioRecording>> record,
        Func<AudioDevice, float[]?, double, SpeakerChannel, Action<double, double>?, CancellationToken, Task> play,
        Func<Task<IReadOnlyList<CameraDevice>>>? listCameras = null,
        Func<CameraDevice, CameraMode?, double, Action<CameraPreview>?, CancellationToken, Task<CameraMeasurement>>? measureCamera = null)
    {
        this.measureCamera = measureCamera ?? CameraDevices.MeasureAsync;
        this.listCameras = listCameras ?? (() => Task.FromResult<IReadOnlyList<CameraDevice>>([]));
        Inputs.CollectionChanged += (_, _) => Sync(InputChoices, NoAudio, Inputs);
        Outputs.CollectionChanged += (_, _) => Sync(OutputChoices, NoAudio, Outputs);
        Cameras.CollectionChanged += (_, _) => Sync(CameraChoices, NoCamera, Cameras);
        this.list = list;
        this.record = record;
        this.play = play;
    }

    /// <summary>True when the system refused the microphone: the view then offers to open the system's privacy settings.</summary>
    public bool MicrophoneDenied
    {
        get => micDenied;
        private set => SetField(ref micDenied, value);
    }

    private bool micDenied;

    private void ReportMicError(AudioDevice device, Exception ex) => OnUi(() =>
    {
        // The settings button is for the system's switch; a no to the app's own question is changed by choosing again.
        var declined = ex is DeviceDeniedException { BySystem: false };
        MicrophoneDenied = !declined && ex is InvalidOperationException && ex.Message.Contains("not allowed", StringComparison.Ordinal);
        MicrophoneText = declined ? Strings.TestsMicDeclined
            : MicrophoneDenied
            ? Strings.TestsMicDenied
            : string.Format(CultureInfo.CurrentCulture, Strings.TestsAudioFailed, device.Name, ex.Message);
        Log?.Invoke(MicrophoneText);
    });

    /// <summary>Opens the system's microphone privacy page (System Settings on macOS, Settings on Windows).</summary>
    public RelayCommand OpenMicrophoneSettingsCommand => field ??= new RelayCommand(() =>
    {
        var target = OperatingSystem.IsMacOS() ? "x-apple.systempreferences:com.apple.preference.security?Privacy_Microphone" : "ms-settings:privacy-microphone";
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch (Exception)
        {
            // Nothing opens it here: the message already says where it is.
        }
    });

    /// <summary>What the chosen microphone, speaker and camera can do, and whether that is good enough for video conferencing.</summary>
    public string InputQuality => owner == RunView && microphone && input != null ? DeviceQuality.Audio(input) : "";

    public string OutputQuality => owner == RunView && speaker && output != null ? DeviceQuality.Audio(output) : "";

    public string CameraQuality => owner == RunView && camera && chosenCamera != null ? DeviceQuality.Camera(chosenCamera) : "";

    /// <summary>The music files the speaker can play (the music branch), shown by name.</summary>
    public IReadOnlyList<string> Sounds { get; } = AudioDevices.Music.Select(name => Path.GetFileNameWithoutExtension(name)).ToList();

    /// <summary>Reads a speaker's system volume, 0 to 1, or null when it has none; replaced in tests.</summary>
    public Func<string, double?> ReadSystemVolume { get; set; } = SystemVolume.Get;

    /// <summary>Sets a speaker's system volume, 0 to 1; false when it cannot be set; replaced in tests.</summary>
    public Func<string, double, bool> WriteSystemVolume { get; set; } = SystemVolume.Set;

    private double volume = 100;
    private bool volumeControllable;
    private double volumeLevel = 100;
    private double lastSystem = 100;
    private bool gliding;

    /// <summary>How fast the speaker's volume follows the knob: the time it takes to cover about two thirds of the way.</summary>
    private const double GlideSeconds = 0.2;

    private const int GlideStepMs = 30;

    /// <summary>With reduced motion the volume follows the knob at once; replaced in tests.</summary>
    public Func<bool> ReduceMotion { get; set; } = () => MotionPolicy.Reduced;

    /// <summary>Off in tests, which call <see cref="StepVolume"/> themselves.</summary>
    public bool GlidesByItself { get; set; } = true;

    /// <summary>Where the knob is, 0 to 100: the volume asked for. The selected speaker's system volume glides to it.</summary>
    public double Volume
    {
        get => volume;
        set
        {
            var clamped = Math.Round(Math.Clamp(value, 0, 100));
            if (!SetField(ref volume, clamped))
            {
                return;
            }
            if (ReduceMotion())
            {
                StepVolume(double.PositiveInfinity);
            }
            else if (!gliding && GlidesByItself)
            {
                _ = Glide();
            }
        }
    }

    /// <summary>The speaker's system volume as it is now, 0 to 100: what the bar shows.</summary>
    public double VolumeLevel
    {
        get => volumeLevel;
        private set => SetField(ref volumeLevel, value);
    }

    private async Task Glide()
    {
        gliding = true;
        try
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var last = 0.0;
            do
            {
                await Task.Delay(GlideStepMs);
                var now = clock.Elapsed.TotalSeconds;
                var elapsed = now - last;
                last = now;
                if (!StepVolume(elapsed))
                {
                    break;
                }
            }
            while (true);
        }
        finally
        {
            gliding = false;
        }
    }

    /// <summary>Moves the speaker's volume part of the way to the knob; true while there is still a way to go.</summary>
    public bool StepVolume(double seconds)
    {
        if (!SpeakerPicked || output is not { } device)
        {
            // No speaker any more: nothing is changed, and the knob rests where the volume is.
            SetField(ref volume, Math.Round(volumeLevel), nameof(Volume));
            return false;
        }
        var next = volumeLevel + ((volume - volumeLevel) * (1 - Math.Exp(-seconds / GlideSeconds)));
        if (Math.Abs(volume - next) < 0.5)
        {
            next = volume;
        }
        VolumeControllable = WriteSystemVolume(device.Name, next / 100);
        VolumeLevel = next;
        lastSystem = next;
        if (!VolumeControllable)
        {
            return false;
        }
        if (next != volume)
        {
            return true;
        }
        // Some speakers have only a few steps: what they settled on is not an outside change.
        lastSystem = ReadSystemVolume(device.Name) * 100 ?? next;
        return false;
    }

    // Takes over a level read from the system: knob and bar both show it, and nothing is written back.
    private void ShowVolume(double level)
    {
        lastSystem = level;
        VolumeLevel = level;
        SetField(ref volume, Math.Round(level), nameof(Volume));
    }

    /// <summary>False when the selected speaker has no volume the computer can set (some USB speakers only have buttons).</summary>
    public bool VolumeControllable
    {
        get => volumeControllable;
        private set
        {
            if (SetField(ref volumeControllable, value))
            {
                OnPropertyChanged(nameof(VolumeNote));
                OnPropertyChanged(nameof(VolumeEnabled));
            }
        }
    }

    /// <summary>Said honestly next to the slider when the speaker's volume cannot be set from here.</summary>
    public string VolumeNote => volumeControllable || !SpeakerPicked ? "" : Strings.TestsVolumeUncontrollable;

    /// <summary>The slider works only on a speaker the person has selected, so it never changes one they did not pick.</summary>
    public bool VolumeEnabled => SpeakerPicked && volumeControllable;

    // Reads the speaker's current volume into the slider, so it always shows what the speaker is set to.
    private void ReadVolume()
    {
        var current = output is { } device ? ReadSystemVolume(device.Name) : null;
        VolumeControllable = current != null;
        OnPropertyChanged(nameof(VolumeNote));
        // With no speaker selected the slider stays where it is.
        if (current is { } level && SpeakerPicked)
        {
            ShowVolume(level * 100);
        }
    }

    private CancellationTokenSource? volumeWatch;

    // While the Tests tab is shown the slider follows the speaker's volume when it is changed outside the app.
    private void WatchVolume()
    {
        volumeWatch?.Cancel();
        volumeWatch = null;
        if (!tabShown || output == null)
        {
            return;
        }
        var mine = volumeWatch = new CancellationTokenSource();
        _ = Task.Run(async () =>
        {
            try
            {
                while (!mine.IsCancellationRequested)
                {
                    await Task.Delay(700, mine.Token).ConfigureAwait(false);
                    if (output is { } device && SpeakerPicked && ReadSystemVolume(device.Name) is { } level)
                    {
                        OnUi(() =>
                        {
                            // Not while the app itself is moving the volume. The knob is in whole numbers, the system's level is not.
                            if (Math.Round(volumeLevel) == volume && Math.Abs((level * 100) - lastSystem) >= 1)
                            {
                                ShowVolume(level * 100);
                            }
                        });
                    }
                }
            }
            catch (OperationCanceledException)
            {
            }
        });
    }

    /// <summary>True once a recording was made: the timed run can loop it on the speaker.</summary>
    public bool HasRecording => recordings.ContainsKey(owner);

    /// <summary>The kept recording as a WAV file's bytes; null when nothing is recorded.</summary>
    public byte[]? RecordingWav() => recordings.GetValueOrDefault(owner) is { } samples ? WavWriter.Write(samples, AudioDevices.SampleRate) : null;

    /// <summary>Under the recording buttons: why Play recording is grey, or nothing when it is ready.</summary>
    public string PlaybackHint => !HasRecording ? Strings.TestsPlaybackNoRecording : !SpeakerPicked ? Strings.TestsPlaybackNoSpeaker : "";

    public bool ShowsPlaybackHint => PlaybackHint.Length > 0;

    public bool HasSeveralSounds => Sounds.Count > 1;

    public string? ChosenSound
    {
        get => AudioDevices.ChosenMusic is { } music ? Path.GetFileNameWithoutExtension(music) : null;
        set => AudioDevices.ChosenMusic = value == null ? null : $"music/{value}.wav";
    }

    /// <summary>Called when a tick changes, so Start can follow; set by the Tests view model.</summary>
    public Action? Changed { get; set; }

    /// <summary>Seconds left of the run's target time, or null when it has none; the speaker plays that long.</summary>
    public Func<double?>? RemainingSeconds { get; set; }

    /// <summary>Record starts a recording from the microphone; pressed again it stops and plays the recording back.</summary>
    public RelayCommand RecordCommand => field ??= new RelayCommand(ToggleRecord, () => CanRecord(PreviewView));

    /// <summary>The Duration test view's Record, grey until that view has a microphone.</summary>
    public RelayCommand RunRecordCommand => field ??= new RelayCommand(ToggleRecord, () => CanRecord(RunView));

    private bool CanRecord(string view) => recordingNow || (!running && !playingNow && !ReferenceEquals(PickedInput(view), NoAudio));

    public string RecordLabel => recordingNow ? Strings.TestsRecordStop : Strings.TestsRecordStart;

    private bool recordingNow;
    private bool discard;
    private bool playingNow;
    private CancellationTokenSource? manual;
    private CancellationTokenSource? sound;

    /// <summary>Raised when a recording starts: the view shows the story to read, with Cancel and Stop recording.</summary>
    public Action? RecordPopup { get; set; }

    public bool IsRecording => recordingNow;

    /// <summary>Stops the recording; it is played back on the speaker.</summary>
    public void StopRecording() => manual?.Cancel();

    /// <summary>Stops the recording and throws it away.</summary>
    public void CancelRecording()
    {
        discard = true;
        manual?.Cancel();
    }

    /// <summary>The speaker's own quick test: plays the test sound for a few seconds, with the bars moving.</summary>
    public RelayCommand PlaySoundCommand => field ??= new RelayCommand(() => TogglePlay(null), () => playingNow || (!running && !recordingNow && SpeakerPicked));

    public string PlaySoundLabel => playingNow && !playingRecording ? Strings.TestsPlayStop : Strings.TestsPlaySound;

    /// <summary>Plays the last recording on the speaker, after Record has made one.</summary>
    public RelayCommand PlayRecordingCommand => field ??= new RelayCommand(() => TogglePlay(recordings.GetValueOrDefault(owner)), () => playingNow || (!running && !recordingNow && SpeakerPicked && HasRecording));

    /// <summary>A speaker is selected in the Preview view (not None): only then can anything play.</summary>
    private bool SpeakerPicked => owner == PreviewView && speaker && output != null;

    /// <summary>A speaker is chosen for the timed run; without one there is nothing to set what it plays.</summary>
    public bool RunSpeakerPicked => owner == RunView && speaker && output != null;

    public string PlayRecordingLabel => playingNow && playingRecording ? Strings.TestsPlayStop : Strings.TestsPlayRecording;

    private bool playingRecording;

    /// <summary>The recording is being played back: its progress is shown.</summary>
    public bool PlayingRecordingNow => playingNow && playingRecording;

    private double playProgress;

    /// <summary>How much of the sound has been played, 0 to 1.</summary>
    public double PlayProgress
    {
        get => playProgress;
        private set => SetField(ref playProgress, value);
    }

    private string playProgressText = "";

    /// <summary>"0:03 / 0:12": the time played and the whole length.</summary>
    public string PlayProgressText
    {
        get => playProgressText;
        private set => SetField(ref playProgressText, value);
    }

    private void ShowPlayProgress(double at, double seconds)
    {
        static string Time(double value) => TimeSpan.FromSeconds(value).ToString(@"m\:ss", CultureInfo.InvariantCulture);
        var played = Math.Clamp(at, 0, seconds);
        PlayProgress = seconds > 0 ? played / seconds : 0;
        PlayProgressText = $"{Time(played)} / {Time(seconds)}";
    }

    private void TogglePlay(float[]? samples)
    {
        ui = SynchronizationContext.Current ?? ui;
        if (playingNow)
        {
            sound?.Cancel();
            return;
        }
        if (Output is not { } device)
        {
            return;
        }
        var mine = sound = new CancellationTokenSource();
        playingRecording = samples != null;
        SpeakerText = "";
        var seconds = samples == null ? SpeakerSeconds : samples.Length / (double)AudioDevices.SampleRate;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        ShowPlayProgress(0, seconds);
        SetPlaying(true);
        var playing = true;
        void Level(double left, double right)
        {
            // Checked on the window's thread: a level still on its way when the sound ends never lands on the emptied bars.
            OnUi(() =>
            {
                if (playing && !mine.IsCancellationRequested)
                {
                    PlayLevel = Scale(left);
                    PlayLevelRight = Scale(right);
                }
            });
            var at = watch.Elapsed.TotalSeconds;
            OnUi(() => ShowPlayProgress(at, seconds));
        }
        _ = Task.Run(async () =>
        {
            try
            {
                await play(device, samples, seconds, SpeakerChannel.Both, Level, mine.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Stopped by the person: the bars simply stop.
            }
            catch (Exception ex)
            {
                OnUi(() =>
                {
                    SpeakerText = string.Format(CultureInfo.CurrentCulture, Strings.TestsAudioFailed, device.Name, ex.Message);
                    Log?.Invoke(SpeakerText);
                });
            }
            finally
            {
                OnUi(() =>
                {
                    playing = false;
                    EmptyPlayBars();
                    SetPlaying(false);
                });
            }
        });
    }

    private void SetPlaying(bool on)
    {
        playingNow = on;
        OnPropertyChanged(nameof(PlaySoundLabel));
        OnPropertyChanged(nameof(PlayRecordingLabel));
        OnPropertyChanged(nameof(PlayingRecordingNow));
        PlaySoundCommand.Refresh();
        PlayRecordingCommand.Refresh();
        RecordCommand.Refresh();
        RunRecordCommand.Refresh();
    }

    private void ToggleRecord()
    {
        ui = SynchronizationContext.Current ?? ui;
        if (recordingNow)
        {
            manual?.Cancel();
            return;
        }
        if (Input is not { } device)
        {
            return;
        }
        var mine = manual = new CancellationTokenSource();
        var view = owner;
        discard = false;
        var lastSound = System.Diagnostics.Stopwatch.StartNew();
        MicrophoneText = "";
        MicrophoneDenied = false;
        DeviceConsent.AskAgain(DeviceConsent.Microphone);
        SetRecording(true);
        RecordPopup?.Invoke();
        // Silence is counted only once the microphone may be opened: the app's own question can be on screen before.
        var allowed = false;
        // Nothing but silence or a very low level for a few seconds: no voice is coming, so stop, drop it and say why.
        _ = Task.Run(async () =>
        {
            try
            {
                while (!mine.IsCancellationRequested)
                {
                    await Task.Delay(250, mine.Token).ConfigureAwait(false);
                    if (Volatile.Read(ref allowed) && lastSound.Elapsed.TotalSeconds >= SilentSeconds)
                    {
                        discard = true;
                        OnUi(() =>
                        {
                            MicrophoneText = string.Format(CultureInfo.CurrentCulture, Strings.TestsRecordSilent, SilentSeconds, SilentBelowDb);
                            Log?.Invoke(MicrophoneText);
                        });
                        mine.Cancel();
                    }
                }
            }
            catch (OperationCanceledException)
            {
            }
        });
        var meter = listeningDone;
        _ = Task.Run(async () =>
        {
            float[]? samples = null;
            try
            {
                // The live meter has the microphone open; it is let go before the recording opens it.
                await meter.ConfigureAwait(false);
                await DeviceConsent.RequireAsync(DeviceConsent.Microphone).ConfigureAwait(false);
                lastSound.Restart();
                Volatile.Write(ref allowed, true);
                samples = (await record(device, 600, (left, right) =>
                {
                    if (Math.Max(left, right) > SilentBelowDb)
                    {
                        lastSound.Restart();
                    }
                    ShowLevel(left, right);
                }, mine.Token).ConfigureAwait(false)).Samples;
            }
            catch (Exception ex)
            {
                // No permission or no microphone: nothing to keep, and the person is told why.
                ReportMicError(device, ex);
            }
            finally
            {
                // The recording has ended, however it ended: its silence watcher ends with it, so it cannot report later.
                mine.Cancel();
            }
            if (discard)
            {
                samples = null;
            }
            await PlayBack(view, samples).ConfigureAwait(false);
        });
    }

    private async Task PlayBack(string view, float[]? samples)
    {
        try
        {
            if (samples is { Length: > 0 })
            {
                // Kept for the Play recording button and for the timed run; nothing plays by itself.
                recordings[view] = samples;
                OnUi(() =>
                {
                    OnPropertyChanged(nameof(HasRecording));
                    OnPropertyChanged(nameof(PlaybackHint));
                    OnPropertyChanged(nameof(ShowsPlaybackHint));
                    PlayRecordingCommand.Refresh();
                });
            }
        }
        catch (Exception)
        {
            // The speaker could not play it: the bars simply stop.
        }
        finally
        {
            OnUi(() => SetRecording(false));
        }
    }

    private void SetRecording(bool on)
    {
        recordingNow = on;
        OnPropertyChanged(nameof(RecordLabel));
        OnPropertyChanged(nameof(IsRecording));
        PlayRecordingCommand.Refresh();
        PlaySoundCommand.Refresh();
        RecordCommand.Refresh();
        RunRecordCommand.Refresh();
        UpdateListening();
    }

    /// <summary>Writes a line to the live log, also outside a test run.</summary>
    public Action<string>? Log { get; set; }

    /// <summary>How many live pictures could not be drawn and were skipped (#944).</summary>
    public int SkippedPictures { get; private set; }

    private string lastSkipReason = "";

    public ObservableCollection<AudioDevice> Inputs { get; } = [];

    public ObservableCollection<AudioDevice> Outputs { get; } = [];

    public ObservableCollection<CameraDevice> Cameras { get; } = [];

    // Preview: the dropdown is the switch. "None" turns the device off, any device turns it on; nothing is on by itself.
    private static readonly AudioDevice NoAudio = new("None", false, default!);
    private static readonly CameraDevice NoCamera = new("None", []);

    // The lists stay the same objects (None first, then what the system lists), so a popup's list is not swapped under the click.
    public ObservableCollection<AudioDevice> InputChoices { get; } = [NoAudio];

    public ObservableCollection<AudioDevice> OutputChoices { get; } = [NoAudio];

    public ObservableCollection<CameraDevice> CameraChoices { get; } = [NoCamera];

    private static void Sync<T>(ObservableCollection<T> choices, T none, IEnumerable<T> found)
    {
        var wanted = new List<T> { none };
        wanted.AddRange(found);
        if (!choices.SequenceEqual(wanted))
        {
            choices.Clear();
            foreach (var item in wanted)
            {
                choices.Add(item);
            }
        }
    }

    // The Preview view and the Duration test view have their own selections. Only one of them holds devices at a time: picking a
    // device in one view sets every device of the other to None.
    private const string PreviewView = "Preview";
    private const string RunView = "Duration";
    private string owner = PreviewView;

    private void Claim(string view)
    {
        if (owner == view)
        {
            return;
        }
        // Nothing of the view left behind stays running or showing (#1294).
        sound?.Cancel();
        if (recordingNow)
        {
            CancelRecording();
        }
        modes[owner] = chosenMode;
        owner = view;
        ChosenMode = modes.TryGetValue(view, out var own) && own != null && CameraModes.Contains(own) ? own : CameraModes.FirstOrDefault();
        // A rate picked in one view is not carried unseen into the other.
        chosenRate = null;
        Microphone = false;
        Speaker = false;
        Camera = false;
        lock (meterGate)
        {
            ResetMeter();
        }
        EmptyPlayBars();
        MicrophoneDenied = false;
        FpsText = "";
        SetFps(null);
        ForgetLost();
        OnPropertyChanged(nameof(HasRecording));
        RaiseChoices();
        PlaySoundCommand.Refresh();
        PlayRecordingCommand.Refresh();
    }

    /// <summary>The Tests tab switched view: the other view's devices are let go, so nothing stays live or on screen (#1237).</summary>
    public void ShowView(string view)
    {
        if (owner != view)
        {
            Claim(view);
            Preview = null;
        }
    }

    private void RaiseChoices()
    {
        RecordCommand.Refresh();
        RunRecordCommand.Refresh();
        foreach (var name in new[]
        {
            nameof(InputChoice), nameof(OutputChoice), nameof(CameraChoice), nameof(RunInputChoice), nameof(RunOutputChoice), nameof(RunCameraChoice),
            nameof(InputQuality), nameof(OutputQuality), nameof(CameraQuality), nameof(ShowsPreviewPicture), nameof(ShowsRunPicture),
            nameof(PlaybackHint), nameof(ShowsPlaybackHint), nameof(InputLabel), nameof(OutputLabel), nameof(CameraLabel), nameof(VolumeEnabled), nameof(VolumeNote),
            nameof(RunSpeakerPicked), nameof(RunCameraPicked), nameof(RunModeLabel), nameof(RateLabel), nameof(ChosenRate),
        })
        {
            OnPropertyChanged(name);
        }
    }

    private AudioDevice PickedInput(string view) => owner == view && microphone && input != null ? input : NoAudio;

    private AudioDevice PickedOutput(string view) => owner == view && speaker && output != null ? output : NoAudio;

    private CameraDevice PickedCamera(string view) => owner == view && camera && chosenCamera != null ? chosenCamera : NoCamera;

    private void PickInput(string view, AudioDevice? value)
    {
        if (value == null || (owner != view && ReferenceEquals(value, NoAudio)))
        {
            return;
        }
        DeviceConsent.AskAgain(DeviceConsent.Microphone);
        Claim(view);
        if (ReferenceEquals(value, NoAudio))
        {
            Microphone = false;
        }
        else
        {
            Input = value;
            Microphone = true;
        }
        RaiseChoices();
    }

    private void PickOutput(string view, AudioDevice? value)
    {
        if (value == null || (owner != view && ReferenceEquals(value, NoAudio)))
        {
            return;
        }
        Claim(view);
        if (ReferenceEquals(value, NoAudio))
        {
            Speaker = false;
        }
        else
        {
            Output = value;
            Speaker = true;
        }
        RaiseChoices();
    }

    private void PickCamera(string view, CameraDevice? value)
    {
        if (value == null || (owner != view && ReferenceEquals(value, NoCamera)))
        {
            return;
        }
        DeviceConsent.AskAgain(DeviceConsent.Camera);
        Claim(view);
        if (ReferenceEquals(value, NoCamera))
        {
            Camera = false;
        }
        else
        {
            ChosenCamera = value;
            Camera = true;
        }
        RaiseChoices();
    }

    /// <summary>The Preview view's devices.</summary>
    public AudioDevice InputChoice
    {
        get => PickedInput(PreviewView);
        set => PickInput(PreviewView, value);
    }

    public AudioDevice OutputChoice
    {
        get => PickedOutput(PreviewView);
        set => PickOutput(PreviewView, value);
    }

    public CameraDevice CameraChoice
    {
        get => PickedCamera(PreviewView);
        set => PickCamera(PreviewView, value);
    }

    /// <summary>The Duration test view's own devices.</summary>
    public AudioDevice RunInputChoice
    {
        get => PickedInput(RunView);
        set => PickInput(RunView, value);
    }

    public AudioDevice RunOutputChoice
    {
        get => PickedOutput(RunView);
        set => PickOutput(RunView, value);
    }

    public CameraDevice RunCameraChoice
    {
        get => PickedCamera(RunView);
        set => PickCamera(RunView, value);
    }

    /// <summary>The live picture belongs to the view that holds the camera.</summary>
    public bool ShowsPreviewPicture => ShowsPreview && owner == PreviewView;

    public bool ShowsRunPicture => ShowsPreview && owner == RunView;

    public bool Camera
    {
        get => camera;
        set
        {
            if (SetField(ref camera, value))
            {
                ForgetLost();
                OnPropertyChanged(nameof(ShowsModes));
                OnPropertyChanged(nameof(ModeLabel));
                RaiseChoices();
                UpdateLive();
                Changed?.Invoke();
            }
        }
    }

    public CameraDevice? ChosenCamera
    {
        get => chosenCamera;
        set
        {
            if (SetField(ref chosenCamera, value))
            {
                ForgetLost();
                FillModes();
                UpdateLive();
            }
        }
    }

    private void FillModes()
    {
        CameraModes.Clear();
        foreach (var mode in chosenCamera == null ? [] : chosenCamera.CommonModes)
        {
            CameraModes.Add(mode);
        }
        var running = chosenCamera?.Running;
        var same = running == null ? null : CameraModes.FirstOrDefault(mode => (mode.Width, mode.Height) == (running.Width, running.Height));
        ChosenMode = same ?? CameraModes.FirstOrDefault();
        // The rate it ran at, when that is not the size's fastest.
        if (same != null && same.Rates.FirstOrDefault(rate => Math.Abs(rate - running!.MaxFps) < 0.01) is > 0 and var rate && rate != same.Rates[0])
        {
            chosenRate = rate;
            OnPropertyChanged(nameof(ChosenRate));
            OnPropertyChanged(nameof(RateLabel));
        }
    }

    /// <summary>The microphone's loudest level in the last buffer, 0 to 1 on a scale from −60 to 0 dBFS; drawn as a bar (#885).</summary>
    public double MicLevel
    {
        get => micLevel;
        private set => SetField(ref micLevel, value);
    }

    /// <summary>The microphone's right channel level, as <see cref="MicLevel"/> is the left one (#918).</summary>
    public double MicLevelRight
    {
        get => micRight;
        private set => SetField(ref micRight, value);
    }

    /// <summary>The recent peak of each channel, 0 to 1: the marker on the bar. It holds a moment, then falls slowly.</summary>
    public double MicPeak
    {
        get => micPeak;
        private set => SetField(ref micPeak, value);
    }

    public double MicPeakRight
    {
        get => micPeakRight;
        private set => SetField(ref micPeakRight, value);
    }

    private double micPeak;
    private double micPeakRight;
    private double peakHoldLeft;
    private double peakHoldRight;
    private double lastMeter;
    private readonly System.Diagnostics.Stopwatch meterClock = System.Diagnostics.Stopwatch.StartNew();

    // Meter ballistics, for the display only (the recording and its checks use the raw levels): the bar rises at once and
    // falls at a steady rate; the peak marker holds for a moment and then falls more slowly.
    private const double MeterRelease = 0.5;
    private const double PeakHoldSeconds = 1;
    private const double PeakRelease = 0.25;

    private void ResetMeter()
    {
        MicLevel = 0;
        MicLevelRight = 0;
        MicPeak = 0;
        MicPeakRight = 0;
    }

    private void Ballistics(double left, double right)
    {
        var now = meterClock.Elapsed.TotalSeconds;
        var elapsed = Math.Clamp(now - lastMeter, 0, 0.5);
        lastMeter = now;
        MicLevel = Math.Max(left, MicLevel - (MeterRelease * elapsed));
        MicLevelRight = Math.Max(right, MicLevelRight - (MeterRelease * elapsed));
        (MicPeak, peakHoldLeft) = Peaked(MicPeak, peakHoldLeft, MicLevel, now, elapsed);
        (MicPeakRight, peakHoldRight) = Peaked(MicPeakRight, peakHoldRight, MicLevelRight, now, elapsed);
    }

    private static (double Peak, double HoldUntil) Peaked(double peak, double holdUntil, double level, double now, double elapsed) =>
        level >= peak ? (level, now + PeakHoldSeconds)
        : now < holdUntil ? (peak, holdUntil)
        : (Math.Max(level, peak - (PeakRelease * elapsed)), holdUntil);

    /// <summary>The camera's latest picture; null before the first one.</summary>
    public Avalonia.Media.Imaging.WriteableBitmap? Preview
    {
        get => preview;
        private set
        {
            if (SetField(ref preview, value))
            {
                OnPropertyChanged(nameof(ShowsPreview));
                OnPropertyChanged(nameof(ShowsPreviewPicture));
                OnPropertyChanged(nameof(ShowsRunPicture));
                OnPropertyChanged(nameof(ShowsNoPicture));
            }
        }
    }

    public bool ShowsPreview => preview != null;

    /// <summary>No picture is showing: the text under the picture says why, and that the system may ask to allow the camera.</summary>
    public bool ShowsNoPicture => preview == null;

    public string NoPictureText => lostCamera is { } lost ? string.Format(CultureInfo.CurrentCulture, Strings.TestsCameraLost, lost)
        : cameraDenied is { } denied ? (denied.BySystem ? Strings.TestsCameraDeniedByWindows : Strings.TestsCameraDeclined)
        : Cameras.Count == 0 ? Strings.TestsNoCameraFound : Strings.TestsNoPictureAllow;

    private DeviceDeniedException? cameraDenied;

    /// <summary>Windows' own camera switch is off: its settings page is offered.</summary>
    public bool CameraBlockedByWindows => cameraDenied is { BySystem: true };

    /// <summary>The timed run's picture box has something to say: the camera is lost or not allowed.</summary>
    public bool ShowsRunNotice => CameraLost || cameraDenied != null;

    private void SetCameraDenied(DeviceDeniedException? value)
    {
        if (cameraDenied != value)
        {
            cameraDenied = value;
            OnPropertyChanged(nameof(NoPictureText));
            OnPropertyChanged(nameof(CameraBlockedByWindows));
            OnPropertyChanged(nameof(ShowsRunNotice));
        }
    }

    public RelayCommand OpenCameraSettingsCommand => field ??= new RelayCommand(() =>
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:privacy-webcam") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log?.Invoke(ex.Message);
        }
    });

    /// <summary>The open camera stopped sending pictures: unplugged, or no longer answering.</summary>
    public bool CameraLost => lostCamera != null;

    private string? lostCamera;

    /// <summary>A camera that sent pictures and then none for this long is lost.</summary>
    public TimeSpan LostAfter { get; set; } = TimeSpan.FromSeconds(3);

    /// <summary>A quiet camera that the system no longer lists is lost after this long: a slow one stays listed.</summary>
    public TimeSpan GoneAfter { get; set; } = TimeSpan.FromMilliseconds(700);

    /// <summary>The large warning over the picture: a lost camera whose entry has not been cleared in the status panel.</summary>
    public bool ShowsLostWarning => CameraLost && !warningCleared;

    private bool warningCleared;
    // The camera last lost: kept while the tab is away, so a Clear pressed then still counts.
    private string? warnedCamera;

    /// <summary>
    /// A Clear was pressed in the status panel: <paramref name="cleared"/> is its line, <paramref name="left"/> how many
    /// lines remain. The camera's own line takes the warning away, and so does the last line, as the panel's name for a
    /// camera can differ from the camera's.
    /// </summary>
    public void DisconnectedCleared(string cleared, int left)
    {
        if (warnedCamera is { } name && (left == 0 || cleared.Contains(name, StringComparison.OrdinalIgnoreCase)))
        {
            warningCleared = true;
            OnPropertyChanged(nameof(ShowsLostWarning));
        }
    }

    // The last picture is never left on screen for a camera that is gone. The message stays, also when pictures come
    // again, until the camera is changed (owner 2026-12-28).
    private void SetLost(string name)
    {
        FpsText = "";
        Preview = null;
        warnedCamera = name;
        if (lostCamera == null)
        {
            warningCleared = false;
            lostCamera = name;
            Log?.Invoke(string.Format(CultureInfo.CurrentCulture, Strings.TestsCameraLostLog, name));
            RaiseLost();
        }
    }

    // Another camera (or none) was chosen, or a new test run starts.
    private void ForgetLost()
    {
        SetCameraDenied(null);
        warningCleared = false;
        warnedCamera = null;
        if (lostCamera != null)
        {
            lostCamera = null;
            RaiseLost();
        }
    }

    private void RaiseLost()
    {
        OnPropertyChanged(nameof(ShowsRunNotice));
        OnPropertyChanged(nameof(CameraLost));
        OnPropertyChanged(nameof(ShowsLostWarning));
        OnPropertyChanged(nameof(NoPictureText));
    }

    /// <summary>A silence between two pictures this long is written in the live log.</summary>
    public TimeSpan StallAfter { get; set; } = TimeSpan.FromSeconds(1);

    // Opens the camera once and watches that pictures keep coming: an unplugged camera goes quiet on some systems, throws
    // on others, or just ends the session. A quiet camera's session is ended.
    private async Task<(CameraMeasurement? Result, bool Lost, Exception? Error)> Watched(
        CameraDevice device, CameraMode? mode, double seconds, Action<CameraPreview> show, CancellationToken cancel)
    {
        using var session = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        var last = 0L;
        var quiet = false;
        var watch = Task.Run(async () =>
        {
            try
            {
                while (true)
                {
                    await Task.Delay(TimeSpan.FromTicks(Math.Min(GoneAfter.Ticks / 2, LostAfter.Ticks / 2)), session.Token).ConfigureAwait(false);
                    var at = Interlocked.Read(ref last);
                    if (at == 0)
                    {
                        continue;
                    }
                    var silence = System.Diagnostics.Stopwatch.GetElapsedTime(at);
                    // The list is asked for only while the camera is quiet.
                    if (silence >= LostAfter || (silence >= GoneAfter && Same(await listCameras().ConfigureAwait(false), device, []) == null))
                    {
                        quiet = true;
                        // The picture goes now: closing a session on a camera that is gone can take a while.
                        OnUi(() =>
                        {
                            if (!cancel.IsCancellationRequested)
                            {
                                SetLost(device.Name);
                            }
                        });
                        session.Cancel();
                        return;
                    }
                }
            }
            catch (OperationCanceledException)
            {
            }
        });
        CameraMeasurement? result = null;
        Exception? error = null;
        try
        {
            result = await measureCamera(device, mode, seconds, picture =>
            {
                if (session.IsCancellationRequested)
                {
                    return;
                }
                var before = Interlocked.Exchange(ref last, System.Diagnostics.Stopwatch.GetTimestamp());
                if (before != 0 && System.Diagnostics.Stopwatch.GetElapsedTime(before) is var silence && silence >= StallAfter)
                {
                    OnUi(() => Log?.Invoke(string.Format(CultureInfo.CurrentCulture, Strings.TestsCameraStalled, device.Name, silence.TotalSeconds)));
                }
                show(picture);
            }, session.Token).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            error = ex;
        }
        // The session is over: a picture still on its way from it is not drawn.
        session.Cancel();
        await watch.ConfigureAwait(false);
        var lost = !cancel.IsCancellationRequested && (quiet || Same(await listCameras().ConfigureAwait(false), device, []) == null);
        return (result, lost, error);
    }

    // The same camera in a new list: by name and id, or one of that name that was not there beside it before (a camera
    // plugged into another port gets a new id). Another camera of the same model is never taken for it.
    private static CameraDevice? Same(IReadOnlyList<CameraDevice> found, CameraDevice device, IReadOnlyCollection<string?> others) =>
        found.FirstOrDefault(other => other.Name == device.Name && other.Id == device.Id)
        ?? (others.Count == 0 ? null : found.FirstOrDefault(other => other.Name == device.Name && !others.Contains(other.Id)));

    // The other cameras of the same name listed beside this one; with none, any camera of that name is this one.
    private List<string?> Namesakes(CameraDevice device) =>
        [.. Cameras.Where(other => other.Name == device.Name && other.Id != device.Id).Select(other => other.Id)];

    private static CameraDevice? Returned(IReadOnlyList<CameraDevice> found, CameraDevice device, List<string?> others) =>
        others.Count == 0
            ? Same(found, device, []) ?? found.FirstOrDefault(other => other.Name == device.Name)
            : Same(found, device, others);

    // The audio and camera callbacks run on their own threads; the window is changed on its own.
    private static double Scale(double db) => double.IsNegativeInfinity(db) ? 0 : Math.Clamp((db + 60) / 60, 0, 1);

    /// <summary>The loudest level of the sound now playing, 0 to 1 on a scale from −60 to 0 dBFS (#900).</summary>
    public double PlayLevel
    {
        get => playLevel;
        private set => SetField(ref playLevel, value);
    }

    /// <summary>The right channel of the sound now playing, as <see cref="PlayLevel"/> is the left one (#918).</summary>
    public double PlayLevelRight
    {
        get => playRight;
        private set => SetField(ref playRight, value);
    }

    private void EmptyPlayBars()
    {
        PlayLevel = 0;
        PlayLevelRight = 0;
    }

    private void ShowLevel(double left, double right) => OnUi(() =>
    {
        Ballistics(Scale(left), Scale(right));
    });

    private int previewPending;

    /// <summary>What the dropdown shows: its own name while nothing is chosen, else the chosen device. The menu still lists None, so a choice can be undone.</summary>
    public string InputLabel => ReferenceEquals(InputChoice, NoAudio) ? Strings.TestsMicrophone : InputChoice.Name;

    public string OutputLabel => ReferenceEquals(OutputChoice, NoAudio) ? Strings.TestsSpeaker : OutputChoice.Name;

    public string CameraLabel => ReferenceEquals(CameraChoice, NoCamera) ? Strings.TestsCameras : CameraChoice.Name;

    public string FpsAverage { get; private set => SetField(ref field, value); } = Strings.TestsNotAvailable;

    public string FpsMin { get; private set => SetField(ref field, value); } = Strings.TestsNotAvailable;

    public string FpsMax { get; private set => SetField(ref field, value); } = Strings.TestsNotAvailable;

    public string FpsDropped { get; private set => SetField(ref field, value); } = Strings.TestsNotAvailable;

    public string FpsWorstGap { get; private set => SetField(ref field, value); } = Strings.TestsNotAvailable;

    // The five numbers are always shown; with nothing measured (no camera, or no picture yet) each says so.
    private void SetFps(CameraLive? live)
    {
        string Shown(Func<CameraLive, string> value) => live == null ? Strings.TestsNotAvailable : value(live);
        FpsAverage = Shown(l => l.Fps.ToString("0.0", CultureInfo.CurrentCulture));
        FpsMin = Shown(l => l.MinFps.ToString("0.0", CultureInfo.CurrentCulture));
        FpsMax = Shown(l => l.MaxFps.ToString("0.0", CultureInfo.CurrentCulture));
        FpsDropped = Shown(l => l.Dropped.ToString(CultureInfo.CurrentCulture));
        FpsWorstGap = Shown(l => string.Format(CultureInfo.CurrentCulture, "{0:0} ms", l.WorstGapMs));
    }

    /// <summary>"29.8 fps, 0 dropped" since the camera was opened while the picture is live; empty when not (#922).</summary>
    public string FpsText
    {
        get;
        private set
        {
            if (SetField(ref field, value))
            {
                if (value.Length == 0)
                {
                    SetFps(null);
                }
            }
        }
    } = "";

    // A picture that arrives while the last one is still being drawn is skipped, so the window always shows the newest
    // one and never falls behind (#922).
    private void ShowPreview(CameraPreview picture)
    {
        if (Interlocked.Exchange(ref previewPending, 1) == 1)
        {
            return;
        }
        OnUi(() =>
        {
            try
            {
                Draw(picture);
            }
            catch (Exception ex)
            {
                // One picture that cannot be drawn is skipped: the camera is measured as frames arrive, not by what is drawn,
                // and an error on the window's own thread would end the whole app (#944). It is counted and named in the
                // live log, once per kind of error, so it is never silent.
                SkippedPictures++;
                var reason = $"{ex.GetType().Name}: {ex.Message}";
                if (reason != lastSkipReason)
                {
                    lastSkipReason = reason;
                    Log?.Invoke(string.Format(CultureInfo.CurrentCulture, Strings.TestsPictureSkipped, SkippedPictures, reason));
                }
            }
            finally
            {
                Volatile.Write(ref previewPending, 0);
            }
        });
    }

    private void Draw(CameraPreview picture)
    {
        // A picture that arrives after the camera was switched off (or its view was left) is never kept on screen.
        if (!camera)
        {
            return;
        }
        if (picture.Live is { Fps: > 0 } live)
        {
            FpsText = string.Format(CultureInfo.CurrentCulture, Strings.TestsCameraLive, live.Fps, live.MinFps, live.MaxFps, live.Dropped, live.WorstGapMs);
            SetFps(live);
        }
        // A lost camera keeps its message; only the numbers go on.
        if (CameraLost)
        {
            return;
        }
        // Two bitmaps used in turn: the picture shown changes reference every frame, so the window really redraws it. Writing
        // into the one bitmap and raising the same value again does not repaint an image (#922).
        if (spare == null || spare.PixelSize.Width != picture.Width || spare.PixelSize.Height != picture.Height)
        {
            spare = NewBitmap(picture);
        }
        var target = spare;
        spare = preview != null && preview.PixelSize == target.PixelSize ? preview : NewBitmap(picture);
        using (var buffer = target.Lock())
        {
            if (buffer.RowBytes == picture.Width * 4)
            {
                System.Runtime.InteropServices.Marshal.Copy(picture.Bgra, 0, buffer.Address, picture.Bgra.Length);
            }
            else
            {
                for (var y = 0; y < picture.Height; y++)
                {
                    System.Runtime.InteropServices.Marshal.Copy(picture.Bgra, y * picture.Width * 4, buffer.Address + (y * buffer.RowBytes), picture.Width * 4);
                }
            }
        }
        Preview = target;
    }

    private Avalonia.Media.Imaging.WriteableBitmap? spare;

    private static Avalonia.Media.Imaging.WriteableBitmap NewBitmap(CameraPreview picture) => new(
        new Avalonia.PixelSize(picture.Width, picture.Height), new Avalonia.Vector(96, 96),
        Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Opaque);

    private SynchronizationContext? ui;

    private void OnUi(Action action)
    {
        if (ui == null || SynchronizationContext.Current == ui)
        {
            action();
        }
        else
        {
            ui.Post(_ => action(), null);
        }
    }

    /// <summary>The sizes the chosen camera lists, biggest first.</summary>
    public ObservableCollection<CameraMode> CameraModes { get; } = [];

    /// <summary>The size picker works only once a camera is selected (not None): until then there is nothing to size.</summary>
    public bool ShowsModes => camera && chosenMode != null;

    /// <summary>The size the picker shows, the biggest by default; empty while no camera is selected.</summary>
    public string ModeLabel => ShowsModes ? chosenMode!.ToString() : "";

    /// <summary>The frame rates the chosen size lists, fastest first.</summary>
    public IReadOnlyList<double> CameraRates => chosenMode?.Rates ?? [];

    private double? chosenRate;

    /// <summary>The frame rate picked for the chosen size; the fastest until another is picked.</summary>
    public double? ChosenRate
    {
        get => chosenRate ?? CameraRates.Cast<double?>().FirstOrDefault();
        set
        {
            // The fastest is the camera's own: nothing is set on the camera for it.
            var rate = value is { } picked && picked != CameraRates.FirstOrDefault() ? picked : (double?)null;
            if (value != null && rate != chosenRate)
            {
                chosenRate = rate;
                OnPropertyChanged(nameof(ChosenRate));
                OnPropertyChanged(nameof(RateLabel));
                UpdateLive();
            }
        }
    }

    public string RateLabel => RunCameraPicked && ChosenRate is { } rate ? string.Format(CultureInfo.CurrentCulture, Strings.TestsFps, rate) : "";

    /// <summary>A camera is chosen for the timed run: its box and its selectors work.</summary>
    public bool RunCameraPicked => owner == RunView && camera && chosenCamera != null;

    public string RunModeLabel => RunCameraPicked ? ModeLabel : "";

    // The size to open the camera at, with the picked frame rate.
    private CameraMode? OpenMode => chosenMode == null || chosenRate == null ? chosenMode : chosenMode with { Rate = chosenRate };

    public CameraMode? ChosenMode
    {
        get => chosenMode;
        set
        {
            if (SetField(ref chosenMode, value))
            {
                chosenRate = null;
                OnPropertyChanged(nameof(CameraRates));
                OnPropertyChanged(nameof(ChosenRate));
                OnPropertyChanged(nameof(RateLabel));
                OnPropertyChanged(nameof(RunModeLabel));
                OnPropertyChanged(nameof(ShowsModes));
                OnPropertyChanged(nameof(ModeLabel));
                UpdateLive();
            }
        }
    }

    /// <summary>How long the camera is watched at each size.</summary>
    public const double CameraSeconds = 5;

    /// <summary>The camera's sizes and frame rates, or why there are none; empty before a run.</summary>
    public string CameraText
    {
        get => cameraText;
        private set
        {
            var view = running ? RunView : owner;
            var changed = cameraTexts.GetValueOrDefault(view, "") != value;
            cameraTexts[view] = value;
            if (SetField(ref cameraText, value) || changed)
            {
                OnPropertyChanged(nameof(PreviewCameraText));
                OnPropertyChanged(nameof(RunCameraText));
                OnPropertyChanged(nameof(ShowsCamera));
                OnPropertyChanged(nameof(AnyShown));
            }
        }
    }

    public bool ShowsCamera => cameraText.Length > 0;

    public bool Microphone
    {
        get => microphone;
        set
        {
            if (SetField(ref microphone, value))
            {
                RaiseChoices();
                UpdateListening();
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
                if (!value)
                {
                    sound?.Cancel();
                    EmptyPlayBars();
                }
                ReadVolume();
                PlaySoundCommand.Refresh();
                PlayRecordingCommand.Refresh();
                RaiseChoices();
                Changed?.Invoke();
            }
        }
    }

    /// <summary>What the speaker plays: false (the default) is the microphone's recording played back, true the test tone (#876).</summary>
    public bool PlayTone
    {
        get => source == SpeakerSource.Tone;
        set => Choose(SpeakerSource.Tone, value);
    }

    /// <summary>The speaker plays back a recording: the default.</summary>
    public bool PlayRecording
    {
        get => source == SpeakerSource.Record;
        set => Choose(SpeakerSource.Record, value);
    }

    private void Choose(SpeakerSource chosen, bool on)
    {
        if (on && source != chosen)
        {
            source = chosen;
            OnPropertyChanged(nameof(PlayTone));
            OnPropertyChanged(nameof(PlayRecording));
        }
    }

    /// <summary>What the speaker plays (#876).</summary>
    private enum SpeakerSource
    {
        Record,
        Tone,
    }

    public AudioDevice? Input
    {
        get => input;
        set
        {
            if (SetField(ref input, value))
            {
                UpdateListening();
            }
        }
    }

    public AudioDevice? Output
    {
        get => output;
        set
        {
            if (SetField(ref output, value))
            {
                ReadVolume();
                WatchVolume();
            }
        }
    }

    /// <summary>Anything audio is ticked.</summary>
    public bool AnyTicked => camera || microphone || speaker;

    /// <summary>The microphone's result, or why there is none; empty before a run.</summary>
    public string MicrophoneText
    {
        get => microphoneText;
        private set
        {
            var view = running ? RunView : owner;
            var changed = microphoneTexts.GetValueOrDefault(view, "") != value;
            microphoneTexts[view] = value;
            if (SetField(ref microphoneText, value) || changed)
            {
                OnPropertyChanged(nameof(PreviewMicrophoneText));
                OnPropertyChanged(nameof(RunMicrophoneText));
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
            var view = running ? RunView : owner;
            var changed = speakerTexts.GetValueOrDefault(view, "") != value;
            speakerTexts[view] = value;
            if (SetField(ref speakerText, value) || changed)
            {
                OnPropertyChanged(nameof(PreviewSpeakerText));
                OnPropertyChanged(nameof(RunSpeakerText));
                OnPropertyChanged(nameof(ShowsSpeaker));
                OnPropertyChanged(nameof(AnyShown));
            }
        }
    }

    public bool ShowsSpeaker => speakerText.Length > 0;

    /// <summary>Either result has something to show.</summary>
    public bool AnyShown => ShowsCamera || ShowsMicrophone || ShowsSpeaker;

    // What each view shows: only its own results.
    private readonly Dictionary<string, string> cameraTexts = [];
    private readonly Dictionary<string, string> microphoneTexts = [];
    private readonly Dictionary<string, string> speakerTexts = [];

    public string PreviewCameraText => cameraTexts.GetValueOrDefault(PreviewView, "");

    public string RunCameraText => cameraTexts.GetValueOrDefault(RunView, "");

    public string PreviewMicrophoneText => microphoneTexts.GetValueOrDefault(PreviewView, "");

    public string RunMicrophoneText => microphoneTexts.GetValueOrDefault(RunView, "");

    public string PreviewSpeakerText => speakerTexts.GetValueOrDefault(PreviewView, "");

    public string RunSpeakerText => speakerTexts.GetValueOrDefault(RunView, "");

    /// <summary>Reads the inputs and outputs the system has now into the pickers, keeping a choice that is still there.</summary>
    public void Refresh()
    {
        IReadOnlyList<AudioDevice> inputs = [], outputs = [];
        var problem = "";
        try
        {
            (inputs, outputs) = list();
            if (inputs.Count == 0 && outputs.Count == 0)
            {
                problem = Strings.TestsAudioNone;
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            problem = string.Format(CultureInfo.CurrentCulture, Strings.TestsAudioUnreadable, $"{ex.GetType().Name}: {ex.Message}");
        }
        // Only a failure goes to the log; a system with no devices is said on the tab.
        if (problem != AudioProblem && problem.Length > 0 && problem != Strings.TestsAudioNone)
        {
            Log?.Invoke(problem);
        }
        AudioProblem = problem;
        ShowAudio(inputs, outputs);
    }

    private void ShowAudio(IReadOnlyList<AudioDevice> inputs, IReadOnlyList<AudioDevice> outputs)
    {
        // A chosen device that is gone is let go, never swapped for another one behind the person's back.
        if (input != null && !inputs.Any(device => device.Name == input.Name))
        {
            Microphone = false;
        }
        if (output != null && !outputs.Any(device => device.Name == output.Name))
        {
            Speaker = false;
        }
        Fill(Inputs, inputs, input, chosen => Input = chosen);
        Fill(Outputs, outputs, output, chosen => Output = chosen);
    }

    /// <summary>Why no audio device is offered: the system lists none, or it could not be asked. Empty when there are some.</summary>
    public string AudioProblem
    {
        get;
        private set
        {
            if (SetField(ref field, value))
            {
                OnPropertyChanged(nameof(HasAudioProblem));
            }
        }
    } = "";

    public bool HasAudioProblem => AudioProblem.Length > 0;

    /// <summary>Reads the cameras the system lists now into the picker, keeping a choice that is still there.</summary>
    public async Task RefreshCamerasAsync() => ShowCameras(await listCameras());

    private void ShowCameras(IReadOnlyList<CameraDevice> found)
    {
        var back = chosenCamera is { } used ? Returned(found, used, Namesakes(used)) : null;
        // A camera in use that is gone stays the choice, so it is reported lost rather than swapped for another one.
        var gone = camera && chosenCamera != null && back == null;
        Cameras.Clear();
        foreach (var device in found)
        {
            // The open camera, listed unchanged, stays the same one: a refresh must not reopen it and restart its numbers.
            var same = chosenCamera is { } open && open.Name == device.Name && open.Id == device.Id && open.Modes.SequenceEqual(device.Modes);
            Cameras.Add(same ? chosenCamera! : device);
        }
        OnPropertyChanged(nameof(NoPictureText));
        if (gone || CameraLost)
        {
            return;
        }
        // Two cameras can share a name (a colour and an infrared one): the same one by its id first.
        ChosenCamera = Cameras.FirstOrDefault(device => device.Name == back?.Name && device.Id == back?.Id) ?? Cameras.FirstOrDefault();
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

    // The live picture (#919): while the Tests tab is shown, the camera is ticked and no test runs, the camera is open
    // and its picture is shown, at the camera's default size. A test run, leaving the tab or unticking closes it.
    private CancellationTokenSource? live;
    private Task livePicture = Task.CompletedTask;
    private bool tabShown;
    private bool minimized;
    private bool running;

    /// <summary>The Tests tab was shown or hidden; call it on the window's thread.</summary>
    public void TabShown(bool shown)
    {
        ui = SynchronizationContext.Current;
        // A microphone or speaker plugged in since the last look is offered when the tab is opened again.
        if (shown && !tabShown && !running && !IsRecording)
        {
            Refresh();
        }
        tabShown = shown;
        UpdateLive();
        WatchVolume();
        WatchDevices();
    }

    /// <summary>How often the camera, microphone and speaker lists are read again while the tab is shown.</summary>
    public TimeSpan DeviceCheckEvery { get; set; } = TimeSpan.FromSeconds(2);

    private CancellationTokenSource? deviceWatch;

    // A device plugged in or out shows in the lists by itself, on every system, USB or not.
    private void WatchDevices()
    {
        deviceWatch?.Cancel();
        deviceWatch = null;
        if (tabShown)
        {
            _ = Follow((deviceWatch = new CancellationTokenSource()).Token);
        }

        async Task Follow(CancellationToken cancel)
        {
            try
            {
                while (true)
                {
                    await CheckDevicesAsync(cancel);
                    await Task.Delay(DeviceCheckEvery, cancel);
                }
            }
            catch (OperationCanceledException)
            {
            }
        }
    }

    // Read off the window's thread; the lists are touched only when something changed, so an open popup is left alone.
    private async Task CheckDevicesAsync(CancellationToken cancel)
    {
        if (running || minimized)
        {
            return;
        }
        var cameras = await Task.Run(listCameras, cancel);
        cancel.ThrowIfCancellationRequested();
        if (!running && !(cameras.Count == Cameras.Count && cameras.Zip(Cameras).All(pair =>
            pair.First.Name == pair.Second.Name && pair.First.Id == pair.Second.Id && pair.First.Modes.SequenceEqual(pair.Second.Modes))))
        {
            ShowCameras(cameras);
            RaiseChoices();
        }
        IReadOnlyList<AudioDevice> inputs, outputs;
        try
        {
            (inputs, outputs) = await Task.Run(list, cancel);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The last lists stay; opening the tab again says why they cannot be read.
            return;
        }
        cancel.ThrowIfCancellationRequested();
        static bool Changed(IReadOnlyList<AudioDevice> now, IReadOnlyList<AudioDevice> shown) =>
            !now.Select(device => (device.Name, device.IsDefault)).SequenceEqual(shown.Select(device => (device.Name, device.IsDefault)));
        if (running || recordingNow || playingNow || !(Changed(inputs, Inputs) || Changed(outputs, Outputs)))
        {
            return;
        }
        AudioProblem = inputs.Count == 0 && outputs.Count == 0 ? Strings.TestsAudioNone : "";
        ShowAudio(inputs, outputs);
        RaiseChoices();
    }

    /// <summary>
    /// The window was minimized or came back: a recording ends, and the camera picture and microphone bars stop while it
    /// cannot be seen. A timed test the person started goes on.
    /// </summary>
    public void WindowMinimized(bool value)
    {
        if (minimized == value)
        {
            return;
        }
        minimized = value;
        if (minimized)
        {
            StopRecording();
        }
        UpdateLive();
    }

    /// <summary>Listens to a microphone and reports its levels until cancelled; replaced in tests.</summary>
    public Func<AudioDevice, Action<double, double>, CancellationToken, Task> Monitor { get; set; } = AudioDevices.MonitorAsync;

    private CancellationTokenSource? listening;
    private readonly Lock meterGate = new();
    private Task listeningDone = Task.CompletedTask;

    // The microphone's bars move at once when it is ticked and the tab is shown, so the app never looks dead (#959).
    private void UpdateListening()
    {
        listening?.Cancel();
        listening = null;
        if (!tabShown || minimized || !microphone || running || recordingNow || Input is not { } device)
        {
            if (!running)
            {
                lock (meterGate)
                {
                    ResetMeter();
                }
            }
            return;
        }
        var mine = listening = new CancellationTokenSource();
        listeningDone = Task.Run(async () =>
        {
            try
            {
                await Monitor(
                    device,
                    (left, right) =>
                    {
                        // A level that arrives after the listening was stopped is dropped, so it cannot show on the reset bars.
                        OnUi(() =>
                        {
                            // Under the same lock as the reset, so a level cannot land between the check and the reset.
                            lock (meterGate)
                            {
                                if (!mine.IsCancellationRequested)
                                {
                                    Ballistics(Scale(left), Scale(right));
                                }
                            }
                        });
                    },
                    mine.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (mine.IsCancellationRequested)
            {
                // Stopped on purpose (another device, a recording or a run): nothing to report.
            }
            catch (Exception ex)
            {
                // No permission or no microphone: no bars, and the person is told why.
                ReportMicError(device, ex);
            }
        });
    }

    private void UpdateLive()
    {
        UpdateListening();
        live?.Cancel();
        live = null;
        if (!tabShown || minimized || !camera || running || CameraLost || chosenCamera is not { } device)
        {
            FpsText = "";
            if (!running)
            {
                // Nothing is live: no picture is left showing, whatever the reason (camera off, other view, tab left).
                Preview = null;
            }
            return;
        }
        Preview = null;
        var mine = live = new CancellationTokenSource();
        var previous = livePicture;
        livePicture = Task.Run(async () =>
        {
            await previous.ConfigureAwait(false);
            while (!mine.IsCancellationRequested)
            {
                var (result, gone, error) = await Watched(device, OpenMode, 3600, picture => { if (!mine.IsCancellationRequested) { ShowPreview(picture); } }, mine.Token).ConfigureAwait(false);
                if (mine.IsCancellationRequested)
                {
                    return;
                }
                // The camera has stopped, for whatever reason: its last picture does not stay on screen.
                OnUi(() =>
                {
                    if (!mine.IsCancellationRequested)
                    {
                        FpsText = "";
                        Preview = null;
                        SetCameraDenied(error as DeviceDeniedException);
                        if (gone)
                        {
                            SetLost(device.Name);
                        }
                    }
                });
                // Lost, no permission or in use: it is not opened again by itself. A session that simply ran out is.
                if (gone || error != null || result is not { HasFrames: true })
                {
                    return;
                }
            }
        });
    }

    /// <summary>Runs the ticked tests one after the other; each line it would log goes to <paramref name="note"/>.</summary>
    public async Task RunAsync(Action<string> note, CancellationToken cancel, bool another = false)
    {
        running = true;
        listening?.Cancel();
        listening = null;
        live?.Cancel();
        live = null;
        await livePicture.ConfigureAwait(true);
        try
        {
            await RunRoundAsync(note, cancel);
        }
        finally
        {
            running = false;
            if (!another)
            {
                UpdateLive();
            }
        }
    }

    /// <summary>Opens the live picture and the microphone bars again after a run of rounds (#959).</summary>
    public void ResumeLive() => UpdateLive();

    private async Task RunRoundAsync(Action<string> note, CancellationToken cancel)
    {
        ui = SynchronizationContext.Current;
        CameraText = "";
        MicrophoneText = "";
        SpeakerText = "";
        ResetMeter();
        EmptyPlayBars();
        Refresh();
        SpeakerFailed = false;
        var tests = new List<Task>();
        if (camera)
        {
            await RefreshCamerasAsync();
            tests.Add(WithLoad(() => RunCamera(note, cancel), () => CameraText, text => CameraText = text, ChosenCamera?.Name));
        }
        // Side by side, so both run for the whole target time.
        if (speaker && !cancel.IsCancellationRequested)
        {
            tests.Add(WithLoad(() => RunSpeaker(note, cancel), () => SpeakerText, text => SpeakerText = text, Output?.Name));
        }
        await Task.WhenAll(tests);
    }

    /// <summary>The speaker of the last round could not play.</summary>
    public bool SpeakerFailed { get; private set; }

    /// <summary>How the computer's processor time is read; replaced in tests.</summary>
    public Func<CpuTimes?> Cpu { get; set; } = SystemLoad.Read;

    /// <summary>A test shorter than this is not judged for computer load.</summary>
    public double MinLoadSeconds { get; set; } = 1;

    // Runs one test and, when the computer itself was busy while it ran, says so next to the result and as a tree
    // warning: a slow computer must not be blamed on USB (#922).
    private async Task WithLoad(Func<Task> run, Func<string> text, Action<string> set, string? device)
    {
        var start = Cpu();
        var timer = System.Diagnostics.Stopwatch.StartNew();
        await run();
        // A reading over a very short time says nothing, so a test that ended at once is not judged.
        var percent = timer.Elapsed.TotalSeconds >= MinLoadSeconds ? CpuLoad.Percent(start, Cpu()) : null;
        if (CpuLoad.IsBusy(percent) && text().Length > 0)
        {
            set(text() + "\n" + string.Format(CultureInfo.CurrentCulture, Strings.TestsComputerBusy, percent));
            if (!string.IsNullOrEmpty(device))
            {
                Warn(device, Strings.TestsWarnComputerBusy);
            }
        }
    }

    /// <summary>The errors the tests measured, one per device and kind, for the tree (#916). Kept until Clear.</summary>
    public List<(string Device, string Text)> Warnings { get; } = [];

    private void Warn(string device, string text)
    {
        if (!Warnings.Contains((device, text)))
        {
            Warnings.Add((device, text));
        }
    }

    private readonly HashSet<string> described = [];

    /// <summary>A new test starts: each camera's sizes are said once again.</summary>
    public void NewTest()
    {
        // A new run starts clean; its rounds keep a loss reported.
        DeviceConsent.AskAgain(DeviceConsent.Camera);
        ForgetLost();
        described.Clear();
    }

    /// <summary>The line in <see cref="CameraText"/> that lists the camera's sizes, the same in every round.</summary>
    public string CameraDescription { get; private set; } = "";

    private async Task RunCamera(Action<string> note, CancellationToken cancel)
    {
        if (ChosenCamera is not { } device)
        {
            CameraText = Strings.TestsNoCamera;
            note(CameraText);
            return;
        }
        // What the camera says it can do first, then what it does at each size tested.
        CameraDescription = DescribeCamera(device);
        var lines = new List<string> { CameraDescription };
        CameraText = lines[0];
        if (described.Add(lines[0]))
        {
            note(lines[0]);
        }
        var modes = OpenMode is { } open ? new List<CameraMode> { open } : [];
        if (modes.Count == 0)
        {
            modes.Add(null!);
        }
        // Each thing is said once, however often a lost camera is tried again.
        void Say(string line)
        {
            if (!lines.Contains(line))
            {
                lines.Add(line);
                CameraText = string.Join('\n', lines);
                note(line);
            }
        }
        foreach (var mode in modes)
        {
            note(string.Format(CultureInfo.CurrentCulture, Strings.TestsLogCameraOpen, device.Name, mode?.ToString() ?? ""));
            while (true)
            {
                var ended = true;
                try
                {
                    // Opened once for the whole test, as Preview opens it: every reopening would start the camera's warm-up over.
                    var (result, lost, error) = await Watched(device, mode, Math.Max(CameraSeconds, RemainingSeconds?.Invoke() ?? 0), ShowPreview, cancel);
                    // The test is over for this size: no picture stays on screen.
                    Preview = null;
                    if (lost)
                    {
                        SetLost(device.Name);
                        if (result is { HasFrames: true })
                        {
                            Say(DescribeMeasurement(device, result));
                        }
                        Warn(device.Name, Strings.TestsWarnCameraLost);
                        Say(string.Format(CultureInfo.CurrentCulture, Strings.TestsCameraLostInRun, device.Name));
                    }
                    else
                    {
                        if (error != null)
                        {
                            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(error);
                        }
                        ended = false;
                        var measured = result!;
                        // Stopped before there was anything to measure: nothing is said about the camera.
                        if (cancel.IsCancellationRequested && !measured.HasFrames)
                        {
                            return;
                        }
                        var bandwidth = BandwidthOf(device, measured);
                        if (bandwidth?.TooBig == true)
                        {
                            Warn(device.Name, Strings.TestsWarnBandwidth);
                        }
                        if (!measured.HasFrames)
                        {
                            Warn(device.Name, Strings.TestsWarnNoFrames);
                        }
                        else if (measured.ManyDropped)
                        {
                            Warn(device.Name, string.Format(CultureInfo.CurrentCulture, Strings.TestsWarnDropped, measured.Dropped));
                        }
                        Say(DescribeMeasurement(device, measured) + Describe(bandwidth));
                    }
                }
                catch (OperationCanceledException)
                {
                    return;
                }
                catch (Exception ex)
                {
                    SetCameraDenied(ex as DeviceDeniedException);
                    Warn(device.Name, Strings.TestsWarnFailed);
                    Say(string.Format(CultureInfo.CurrentCulture, Strings.TestsCameraFailed, device.Name, ex.Message));
                }
                // A lost or unopenable camera is tried again for as long as the test has time left.
                if (!ended || cancel.IsCancellationRequested || RemainingSeconds?.Invoke() is not > 1)
                {
                    break;
                }
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(1), cancel);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }

    /// <summary>The link speed of a connected device by its name, from the tree; null when not found. Set by the tests panel.</summary>
    public Func<string, UsbLinkSpeed?>? LinkOf { get; set; }

    private CameraBandwidth? BandwidthOf(CameraDevice device, CameraMeasurement result) =>
        result.HasFrames && !string.IsNullOrEmpty(result.Format)
            ? CameraBandwidth.Of(result.Format, result.Width, result.Height, result.Fps, LinkOf?.Invoke(device.Name))
            : null;

    /// <summary>The format, and for a camera on USB the calculated picture data; "" when the format is unknown.</summary>
    public static string Describe(CameraBandwidth? info)
    {
        if (info == null || info.Format.Length == 0)
        {
            return "";
        }
        if (info.Compressed)
        {
            return " " + string.Format(CultureInfo.CurrentCulture, Strings.TestsCameraCompressed, info.Format);
        }
        // No rate for a camera not found on USB (a built-in one): there is no cable it would describe.
        if (info.RequiredMbps is not { } need || info.LinkMbps is not { } link)
        {
            return " " + string.Format(CultureInfo.CurrentCulture, Strings.TestsCameraFormatOnly, info.Format);
        }
        if (!info.SentUncompressed)
        {
            return " " + string.Format(CultureInfo.CurrentCulture, Strings.TestsCameraDecoded, info.Format, need);
        }
        return " " + string.Format(CultureInfo.CurrentCulture, info.TooBig == true ? Strings.TestsCameraRawTooBig : Strings.TestsCameraRawOnLink, info.Format, need, link);
    }

    /// <summary>"BRIO: 1920×1080, 29.8 fps over 5.0 s, 0 dropped frames, longest gap 41 ms."</summary>
    public static string DescribeMeasurement(CameraDevice device, CameraMeasurement result) => result.HasFrames
        ? string.Format(CultureInfo.CurrentCulture, Strings.TestsCameraMeasured, device.Name, result.Width, result.Height, result.Fps, result.Seconds, result.Dropped, result.WorstGapMs, result.MinFps, result.MaxFps)
        : string.Format(CultureInfo.CurrentCulture, Strings.TestsCameraNoFrames, device.Name);

    /// <summary>"BRIO: 3840×2160 up to 30 fps, 1920×1080 up to 60 fps."</summary>
    public static string DescribeCamera(CameraDevice device) => device.Modes.Count == 0
        ? string.Format(CultureInfo.CurrentCulture, Strings.TestsCameraNoModes, device.Name)
        : string.Format(CultureInfo.CurrentCulture, Strings.TestsCameraModes, device.Name, string.Join(", ", device.Modes));

    private async Task RunSpeaker(Action<string> note, CancellationToken cancel)
    {
        if (Output is not { } device)
        {
            SpeakerText = Strings.TestsNoSpeaker;
            note(SpeakerText);
            return;
        }
        // The full test never records: nobody may be at the computer. It plays the test sound for the whole run, or for a
        // few seconds when the run has no target time. A recording is made and played back with the Record button.
        var seconds = Math.Max(SpeakerSeconds, RemainingSeconds?.Invoke() ?? 0);
        note(string.Format(CultureInfo.CurrentCulture, Strings.TestsLogPlaying, device.Name));
        var played = System.Diagnostics.Stopwatch.StartNew();
        var recording = source == SpeakerSource.Tone ? null : recordings.GetValueOrDefault(RunView);
        try
        {
            // A recording is looped to fill the whole run, like the music.
            // No bars here: the Duration view has none, and Preview's show only Preview's own sound.
            await play(device, recording == null ? null : AudioDevices.Repeated(recording, (int)(seconds * AudioDevices.SampleRate)), seconds, SpeakerChannel.Both, null, cancel);
            SpeakerText = recording == null
                ? string.Format(CultureInfo.CurrentCulture, Strings.TestsSpeakerPlayed, device.Name, TestTone.Frequency, seconds)
                : string.Format(CultureInfo.CurrentCulture, Strings.TestsSpeakerPlayedBack, device.Name);
            note(SpeakerText);
        }
        catch (OperationCanceledException)
        {
            // Stopped: what was played up to then is still reported.
            if (played.Elapsed.TotalSeconds >= 1)
            {
                SpeakerText = recording == null
                    ? string.Format(CultureInfo.CurrentCulture, Strings.TestsSpeakerPlayed, device.Name, TestTone.Frequency, Math.Floor(played.Elapsed.TotalSeconds))
                    : string.Format(CultureInfo.CurrentCulture, Strings.TestsSpeakerPlayedBack, device.Name);
                note(SpeakerText);
            }
        }
        catch (Exception ex)
        {
            SpeakerFailed = true;
            SpeakerText = string.Format(CultureInfo.CurrentCulture, Strings.TestsAudioFailed, device.Name, ex.Message);
            Warn(device.Name, Strings.TestsWarnFailed);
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
