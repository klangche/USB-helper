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
        vm.CameraChoice = camera;
        Assert.True(vm.ShowsModes);
        Assert.Equal(1920, vm.ChosenMode!.Width);
        vm.CameraChoice = vm.CameraChoices[0];
        Assert.False(vm.ShowsModes);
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
    public void The_slider_sets_only_the_app_and_the_system_volume_is_shown()
    {
        var speaker = new AudioDevice("Speaker", true, default!);
        var app = new List<float>();
        var vm = new AvTestsViewModel(() => ([], [speaker]), (_, s, _, _) => Task.FromResult(new AudioRecording(new MicrophoneResult(s, -6, -20, 0, 0), [])),
            (_, _, _, _, _, _) => Task.CompletedTask)
        {
            ReadSystemVolume = _ => (0.35, false),
            SetTestVolume = app.Add,
        };
        vm.Refresh();
        Assert.Equal("System volume: 35 %", vm.SystemVolumeText);
        vm.Volume = 80;
        Assert.Equal(0.8f, Assert.Single(app));
        Assert.Equal("System volume: 35 %", vm.SystemVolumeText);
        void Reread()
        {
            vm.Output = null;
            vm.Output = speaker;
        }
        vm.ReadSystemVolume = _ => (0.05, false);
        Reread();
        Assert.Contains("very low", vm.SystemVolumeText);
        vm.ReadSystemVolume = _ => (0.5, true);
        Reread();
        Assert.Equal("System volume: muted", vm.SystemVolumeText);
        vm.ReadSystemVolume = _ => null;
        Reread();
        Assert.Contains("on the device", vm.SystemVolumeText);
    }

    [Fact]
    public void The_dropdown_shows_its_own_name_until_a_device_is_chosen()
    {
        var vm = new AvTestsViewModel(() => ([], []), (_, s, _, _) => Task.FromResult(new AudioRecording(new MicrophoneResult(s, -6, -20, 0, 0), [])),
            (_, _, _, _, _, _) => Task.CompletedTask);
        Assert.Equal("Microphone", vm.InputLabel);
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
}
