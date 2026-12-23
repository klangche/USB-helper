using UsbHelper.App.AvTest;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.AvTest;

namespace UsbHelper.App.Tests;

public class CameraSizePickerTests
{
    [Fact]
    public async Task The_size_picker_shows_only_when_a_camera_is_selected_and_defaults_to_the_biggest()
    {
        var camera = new CameraDevice("Cam", [new CameraMode(1920, 1080, 30), new CameraMode(1280, 720, 30)]);
        var vm = new AvTestsViewModel(() => ([], []), (_, _, _, _) => Task.FromResult<AudioRecording>(null!), (_, _, _, _, _, _) => Task.CompletedTask,
            () => Task.FromResult<IReadOnlyList<CameraDevice>>([camera]));
        await vm.RefreshCamerasAsync();
        Assert.False(vm.ShowsModes);
        Assert.Equal("", vm.ModeLabel);
        vm.CameraChoice = camera;
        Assert.True(vm.ShowsModes);
        Assert.NotEqual("", vm.ModeLabel);
        Assert.Equal(1920, vm.ChosenMode!.Width);
        vm.CameraChoice = vm.CameraChoices[0];
        Assert.False(vm.ShowsModes);
        Assert.Equal("", vm.ModeLabel);
    }

    [Fact]
    public async Task Preview_and_Duration_have_their_own_devices_and_picking_in_one_resets_the_other()
    {
        var camera = new CameraDevice("Cam", [new CameraMode(1920, 1080, 30)]);
        var mic = new AudioDevice("Mic", true, default);
        var vm = new AvTestsViewModel(() => ([mic], []), (_, _, _, _) => Task.FromResult<AudioRecording>(null!), (_, _, _, _, _, _) => Task.CompletedTask,
            () => Task.FromResult<IReadOnlyList<CameraDevice>>([camera]));
        vm.Refresh();
        await vm.RefreshCamerasAsync();
        vm.CameraChoice = camera;
        Assert.True(vm.Camera);
        Assert.Equal("None", vm.RunCameraChoice.Name);
        vm.RunInputChoice = vm.InputChoices[1];
        Assert.False(vm.Camera);
        Assert.Equal("None", vm.CameraChoice.Name);
        Assert.Equal("Mic", vm.RunInputChoice.Name);
        Assert.Equal("None", vm.InputChoice.Name);
    }

    [Fact]
    public void Play_is_disabled_until_a_speaker_is_selected_and_the_choice_lists_keep_their_identity()
    {
        var speaker = new AudioDevice("Speaker", true, default);
        var vm = new AvTestsViewModel(() => ([], [speaker]), (_, _, _, _) => Task.FromResult<AudioRecording>(null!), (_, _, _, _, _, _) => Task.CompletedTask);
        var list = vm.OutputChoices;
        vm.Refresh();
        Assert.Same(list, vm.OutputChoices);
        Assert.False(vm.PlaySoundCommand.CanExecute(null));
        vm.OutputChoice = vm.OutputChoices[1];
        Assert.True(vm.PlaySoundCommand.CanExecute(null));
        vm.OutputChoice = vm.OutputChoices[0];
        Assert.False(vm.PlaySoundCommand.CanExecute(null));
    }

    [Fact]
    public void The_slider_starts_at_the_speakers_system_volume_sets_it_and_says_when_it_cannot()
    {
        var speaker = new AudioDevice("Speaker", true, default);
        var set = new List<double>();
        var vm = new AvTestsViewModel(() => ([], [speaker]), (_, _, _, _) => Task.FromResult<AudioRecording>(null!), (_, _, _, _, _, _) => Task.CompletedTask)
        {
            ReduceMotion = () => true,
            ReadSystemVolume = _ => 0.35,
            WriteSystemVolume = (_, level) =>
            {
                set.Add(level);
                return true;
            },
        };
        vm.Refresh();
        // Nothing selected yet: the slider cannot touch any speaker.
        Assert.False(vm.VolumeEnabled);
        vm.OutputChoice = vm.OutputChoices[1];
        Assert.True(vm.VolumeEnabled);
        Assert.Equal(35, vm.Volume);
        Assert.True(vm.VolumeControllable);
        vm.Volume = 80;
        Assert.Equal([0.8], set);

        vm.ReadSystemVolume = _ => null;
        vm.Output = new AudioDevice("USB speaker", false, default);
        Assert.False(vm.VolumeControllable);
        Assert.NotEmpty(vm.VolumeNote);
    }

    [Fact]
    public void The_dropdown_shows_its_own_name_until_a_device_is_chosen()
    {
        var vm = new AvTestsViewModel(() => ([], []), (_, s, _, _) => Task.FromResult(new AudioRecording(new MicrophoneResult(s, -6, -20, 0, 0), [])),
            (_, _, _, _, _, _) => Task.CompletedTask);
        Assert.Equal("Microphone", vm.InputLabel);
        Assert.Equal("n/a", vm.FpsAverage);
        Assert.Equal("n/a", vm.FpsWorstGap);
        Assert.Equal("Speaker", vm.OutputLabel);
        Assert.Equal("None", vm.InputChoices[0].Name);
    }

    [Fact]
    public void Record_is_grey_until_a_microphone_is_chosen_in_that_view()
    {
        var mic = new AudioDevice("Mic", true, default!);
        var vm = new AvTestsViewModel(() => ([mic], []), (_, s, _, _) => Task.FromResult(new AudioRecording(new MicrophoneResult(s, -6, -20, 0, 0), [])),
            (_, _, _, _, _, _) => Task.CompletedTask);
        vm.Refresh();
        Assert.False(vm.RecordCommand.CanExecute(null));
        vm.InputChoice = mic;
        Assert.True(vm.RecordCommand.CanExecute(null));
        Assert.False(vm.RunRecordCommand.CanExecute(null));
    }

    [Fact]
    public async Task A_recording_that_fails_at_once_is_not_later_called_silent()
    {
        var mic = new AudioDevice("Mic", true, default!);
        var vm = new AvTestsViewModel(() => ([mic], []), (_, _, _, _) => Task.FromException<AudioRecording>(new InvalidOperationException("NoDevice")),
            (_, _, _, _, _, _) => Task.CompletedTask);
        var lines = new List<string>();
        vm.Log = line => { lock (lines) { lines.Add(line); } };
        vm.Refresh();
        vm.InputChoice = mic;
        vm.RecordCommand.Execute(null);
        await Task.Delay(TimeSpan.FromSeconds(6));
        Assert.False(vm.IsRecording);
        Assert.Single(lines);
    }

    [Fact]
    public void The_slider_moves_only_for_the_selected_speaker_also_when_another_is_the_default()
    {
        var usb = new AudioDevice("USB speaker", true, default!);
        var builtIn = new AudioDevice("Built-in speakers", false, default!);
        var levels = new Dictionary<string, double> { [usb.Name] = 0.2, [builtIn.Name] = 0.6 };
        var set = new List<(string, double)>();
        var vm = new AvTestsViewModel(() => ([], [usb, builtIn]), (_, s, _, _) => Task.FromResult(new AudioRecording(new MicrophoneResult(s, -6, -20, 0, 0), [])),
            (_, _, _, _, _, _) => Task.CompletedTask)
        {
            ReduceMotion = () => true,
            ReadSystemVolume = name => levels[name],
            WriteSystemVolume = (name, level) =>
            {
                set.Add((name, level));
                levels[name] = level;
                return true;
            },
        };
        vm.Refresh();
        // No speaker selected: the slider does not move, though the default has its own level.
        Assert.Equal(100, vm.Volume);
        vm.OutputChoice = builtIn;
        Assert.Equal(60, vm.Volume);
        vm.Volume = 30;
        Assert.Equal((builtIn.Name, 0.3), Assert.Single(set));
        vm.OutputChoice = vm.OutputChoices[0];
        levels[builtIn.Name] = 0.9;
        vm.Refresh();
        Assert.Equal(30, vm.Volume);
    }

    [Fact]
    public void The_volume_glides_after_the_knob_and_turning_back_never_reaches_the_first_target()
    {
        var speaker = new AudioDevice("Speaker", true, default!);
        var system = 1.0;
        var vm = new AvTestsViewModel(() => ([], [speaker]), (_, s, _, _) => Task.FromResult(new AudioRecording(new MicrophoneResult(s, -6, -20, 0, 0), [])),
            (_, _, _, _, _, _) => Task.CompletedTask)
        {
            ReduceMotion = () => false,
            GlidesByItself = false,
            ReadSystemVolume = _ => system,
            WriteSystemVolume = (_, level) =>
            {
                system = level;
                return true;
            },
        };
        vm.Refresh();
        vm.OutputChoice = speaker;
        vm.Volume = 20;
        Assert.Equal(1.0, system);
        Assert.True(vm.StepVolume(0.1));
        Assert.InRange(vm.VolumeLevel, 40, 80);
        vm.Volume = 50;
        while (vm.StepVolume(0.1))
        {
            Assert.True(vm.VolumeLevel >= 50);
        }
        Assert.Equal(50, vm.VolumeLevel);
        Assert.Equal(0.5, system);
    }

    [Fact]
    public async Task The_slider_follows_every_change_made_outside_the_app_not_only_the_first()
    {
        var speaker = new AudioDevice("Speaker", true, default!);
        var system = 0.5;
        var vm = new AvTestsViewModel(() => ([], [speaker]), (_, s, _, _) => Task.FromResult(new AudioRecording(new MicrophoneResult(s, -6, -20, 0, 0), [])),
            (_, _, _, _, _, _) => Task.CompletedTask)
        {
            ReadSystemVolume = _ => Volatile.Read(ref system),
            WriteSystemVolume = (_, _) => true,
        };
        vm.Refresh();
        vm.OutputChoice = speaker;
        vm.TabShown(true);
        // Levels between whole numbers, as macOS gives them.
        foreach (var level in new[] { 0.4375, 0.8125, 0.1875 })
        {
            Volatile.Write(ref system, level);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (vm.VolumeLevel != level * 100 && clock.Elapsed < TimeSpan.FromSeconds(20))
            {
                await Task.Delay(50);
            }
            Assert.Equal(level * 100, vm.VolumeLevel);
            Assert.Equal(Math.Round(level * 100), vm.Volume);
        }
        vm.TabShown(false);
    }
}
