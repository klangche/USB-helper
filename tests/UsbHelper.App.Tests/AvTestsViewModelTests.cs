using UsbHelper.App.AvTest;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.AvTest;
using UsbHelper.Core.Detection;

namespace UsbHelper.App.Tests;

public class AvTestsViewModelTests
{
    private static readonly AudioDevice Mic = new("USB Mic", true, default);
    private static readonly AudioDevice Speaker = new("USB Speaker", true, default);

    private static AvTestsViewModel Make(List<string>? played = null, Func<AudioDevice, double, Action<double, double>?, CancellationToken, Task<AudioRecording>>? record = null)
    {
        var vm = new AvTestsViewModel(
            () => ([Mic], [Speaker]),
            record ?? ((_, seconds, _, _) => Task.FromResult(new AudioRecording(new MicrophoneResult(seconds, -6, -20, 0, 0), [0.1f]))),
            (device, samples, _, _, _, _) =>
            {
                played?.Add(samples == null ? device.Name : $"{device.Name} recording");
                return Task.CompletedTask;
            });
        vm.Refresh();
        return vm;
    }

    // #916: an error the test measured is kept by device name, for the tree.
    [Fact]
    public async Task A_silent_microphone_is_kept_as_a_warning_for_the_tree()
    {
        var vm = Make(record: (_, seconds, _, _) => Task.FromResult(new AudioRecording(new MicrophoneResult(seconds, double.NegativeInfinity, double.NegativeInfinity, 0, seconds), [0f])));
        vm.Microphone = true;
        await vm.RunAsync(_ => { }, CancellationToken.None);
        Assert.Equal([("USB Mic", Strings())], vm.Warnings);
    }

    private static string Strings() => UsbHelper.App.Resources.Strings.TestsWarnSilent;

    // #918: the speaker plays on the chosen channel, left then right by default.
    [Fact]
    public async Task The_speaker_always_plays_both_channels()
    {
        var channels = new List<SpeakerChannel>();
        var vm = new AvTestsViewModel(() => ([Mic], [Speaker]),
            (_, seconds, _, _) => Task.FromResult(new AudioRecording(new MicrophoneResult(seconds, -6, -20, 0, 0), [0.1f])),
            (_, _, _, channel, _, _) =>
            {
                channels.Add(channel);
                return Task.CompletedTask;
            });
        vm.Refresh();
        vm.Speaker = true;
        vm.PlayTone = true;
        await vm.RunAsync(_ => { }, CancellationToken.None);
        Assert.Equal([SpeakerChannel.Both], channels);
    }

    // #919: with the Camera ticked and the tab shown, the camera is open and showing its picture; hiding the tab closes it.
    [Fact]
    public async Task The_camera_shows_live_while_the_tab_is_shown_and_it_is_ticked()
    {
        var camera = new CameraDevice("Cam", [new CameraMode(1280, 720, 30)]);
        var opened = new TaskCompletionSource();
        var closed = new TaskCompletionSource();
        var vm = new AvTestsViewModel(() => ([], []), (_, s, _, _) => Task.FromResult(new AudioRecording(new MicrophoneResult(s, -6, -20, 0, 0), [0.1f])),
            (_, _, _, _, _, _) => Task.CompletedTask, () => Task.FromResult<IReadOnlyList<CameraDevice>>([camera]),
            async (_, _, _, _, cancel) =>
            {
                opened.TrySetResult();
                try
                {
                    await Task.Delay(Timeout.Infinite, cancel);
                }
                finally
                {
                    closed.TrySetResult();
                }
                return new CameraMeasurement(0, 0, 0, 0, 0, 0, 0);
            });
        await vm.RefreshCamerasAsync();
        vm.Camera = true;
        vm.TabShown(true);
        await opened.Task.WaitAsync(TimeSpan.FromSeconds(5));
        vm.TabShown(false);
        await closed.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    // #922: a raw format that needs more than the camera's link carries is said so and kept as a tree warning.
    [Fact]
    public async Task A_raw_format_too_big_for_the_link_is_reported_and_warned()
    {
        var camera = new CameraDevice("Cam", [new CameraMode(1920, 1080, 30)]);
        var vm = new AvTestsViewModel(() => ([], []), (_, s, _, _) => Task.FromResult(new AudioRecording(new MicrophoneResult(s, -6, -20, 0, 0), [0.1f])),
            (_, _, _, _, _, _) => Task.CompletedTask, () => Task.FromResult<IReadOnlyList<CameraDevice>>([camera]),
            (_, mode, _, _, _) => Task.FromResult(new CameraMeasurement(1920, 1080, 150, 5, 29.8, 0, 40) { Format = "YUY2" }))
        {
            LinkOf = _ => UsbLinkSpeed.High,
        };
        await vm.RefreshCamerasAsync();
        vm.Camera = true;
        await vm.RunAsync(_ => { }, CancellationToken.None);
        Assert.Contains("YUY2", vm.CameraText);
        Assert.Contains("more than a 480 Mbit/s link carries", vm.CameraText);
        Assert.Contains(("Cam", UsbHelper.App.Resources.Strings.TestsWarnBandwidth), vm.Warnings);
    }

    // #922: when the computer itself was busy during a test, the result says so and the device gets a warning.
    [Fact]
    public async Task A_busy_computer_is_said_next_to_the_result()
    {
        var readings = new Queue<CpuTimes?>([new CpuTimes(0, 0), new CpuTimes(950, 1000)]);
        var vm = Make();
        vm.Cpu = () => readings.Count > 0 ? readings.Dequeue() : null;
        vm.MinLoadSeconds = 0;
        vm.Microphone = true;
        await vm.RunAsync(_ => { }, CancellationToken.None);
        Assert.Contains("computer itself was busy", vm.MicrophoneText);
        Assert.Contains(("USB Mic", UsbHelper.App.Resources.Strings.TestsWarnComputerBusy), vm.Warnings);
    }

    [Fact]
    public async Task A_quiet_computer_adds_nothing()
    {
        var readings = new Queue<CpuTimes?>([new CpuTimes(0, 0), new CpuTimes(100, 1000)]);
        var vm = Make();
        vm.Cpu = () => readings.Count > 0 ? readings.Dequeue() : null;
        vm.MinLoadSeconds = 0;
        vm.Microphone = true;
        await vm.RunAsync(_ => { }, CancellationToken.None);
        Assert.DoesNotContain("busy", vm.MicrophoneText);
    }

    [Fact]
    public void The_default_device_is_chosen()
    {
        var vm = Make();
        Assert.Equal(Mic, vm.Input);
        Assert.Equal(Speaker, vm.Output);
    }

    [Fact]
    public async Task Only_ticked_tests_run()
    {
        var played = new List<string>();
        var vm = Make(played);
        vm.Microphone = true;
        var log = new List<string>();
        await vm.RunAsync(log.Add, CancellationToken.None);
        Assert.True(vm.ShowsMicrophone);
        Assert.False(vm.ShowsSpeaker);
        Assert.Empty(played);
        Assert.Contains("USB Mic", vm.MicrophoneText);
    }

    [Fact]
    public async Task The_speaker_plays_the_test_tone_on_the_chosen_output()
    {
        var played = new List<string>();
        var vm = Make(played);
        vm.Speaker = true;
        vm.PlayTone = true;
        await vm.RunAsync(_ => { }, CancellationToken.None);
        Assert.Equal(["USB Speaker"], played);
        Assert.True(vm.ShowsSpeaker);
    }

    [Fact]
    public async Task Record_is_the_default_and_plays_back_what_the_microphone_heard()
    {
        var played = new List<string>();
        var vm = Make(played);
        Assert.True(vm.PlayRecording);
        vm.Microphone = true;
        vm.Speaker = true;
        await vm.RunAsync(_ => { }, CancellationToken.None);
        Assert.Equal(["USB Speaker recording"], played);
    }

    [Fact]
    public async Task Record_with_only_the_speaker_ticked_records_first()
    {
        var played = new List<string>();
        var vm = Make(played);
        vm.Speaker = true;
        await vm.RunAsync(_ => { }, CancellationToken.None);
        Assert.Equal(["USB Speaker recording"], played);
        Assert.False(vm.ShowsMicrophone);
    }

    [Fact]
    public async Task A_failing_device_is_reported_not_thrown()
    {
        var vm = Make(record: (_, _, _, _) => throw new InvalidOperationException("denied"));
        vm.Microphone = true;
        await vm.RunAsync(_ => { }, CancellationToken.None);
        Assert.Contains("denied", vm.MicrophoneText);
    }

    [Fact]
    public void A_silent_recording_says_so()
    {
        var text = AvTestsViewModel.Describe(Mic, new MicrophoneResult(5, double.NegativeInfinity, double.NegativeInfinity, 0, 5));
        Assert.Contains("every sample is zero", text);
    }

    [Fact]
    public async Task The_camera_test_lists_sizes_then_measures_the_chosen_one()
    {
        var camera = new CameraDevice("BRIO", [new CameraMode(1920, 1080, 60), new CameraMode(1280, 720, 30)]);
        var vm = new AvTestsViewModel(() => ([], []), (_, s, _, _) => Task.FromResult(new AudioRecording(new MicrophoneResult(s, -6, -20, 0, 0), [0.1f])), (_, _, _, _, _, _) => Task.CompletedTask, () => Task.FromResult<IReadOnlyList<CameraDevice>>([camera]),
            (_, mode, _, _, _) => Task.FromResult(new CameraMeasurement(mode!.Width, mode.Height, 150, 5, 29.8, 1, 90)));
        vm.Camera = true;
        await vm.RunAsync(_ => { }, CancellationToken.None);
        Assert.Contains("1920×1080 delivered, 29.8 fps", vm.CameraText);
        Assert.Contains("1 dropped frames", vm.CameraText);
        Assert.DoesNotContain("1280×720 delivered", vm.CameraText);
        Assert.StartsWith("BRIO: 1920×1080 up to 60 fps, 1280×720 up to 30 fps.", vm.CameraText);
    }

    [Fact]
    public void Summarize_keeps_each_size_once_with_its_best_rate_biggest_first()
    {
        var modes = CameraDevice.Summarize([new CameraMode(640, 480, 30), new CameraMode(1920, 1080, 30), new CameraMode(1920, 1080, 60), new CameraMode(0, 0, 5)]);
        Assert.Equal([new CameraMode(1920, 1080, 60) { IsNative = true }, new CameraMode(640, 480, 30)], modes);
    }

    [Fact]
    public async Task The_native_size_is_offered_first_and_chosen()
    {
        var camera = new CameraDevice("BRIO", [new CameraMode(1920, 1080, 60), new CameraMode(1600, 896, 30), new CameraMode(1280, 720, 30)]);
        var vm = new AvTestsViewModel(() => ([], []), (_, s, _, _) => Task.FromResult(new AudioRecording(new MicrophoneResult(s, -6, -20, 0, 0), [])),
            (_, _, _, _, _, _) => Task.CompletedTask, () => Task.FromResult<IReadOnlyList<CameraDevice>>([camera]));
        await vm.RefreshCamerasAsync();
        Assert.Equal([(1920, 1080), (1280, 720)], vm.CameraModes.Select(mode => (mode.Width, mode.Height)));
        Assert.Equal(1920, vm.ChosenMode!.Width);
        Assert.True(vm.ChosenMode.IsNative);
    }

    // #959: ticking the microphone with the tab shown starts the bars at once, without a test run.
    [Fact]
    public async Task Ticking_the_microphone_starts_its_bars_at_once()
    {
        var started = new TaskCompletionSource();
        var vm = new AvTestsViewModel(() => ([Mic], [Speaker]), (_, s, _, _) => Task.FromResult(new AudioRecording(new MicrophoneResult(s, -6, -20, 0, 0), [])),
            (_, _, _, _, _, _) => Task.CompletedTask)
        {
            Monitor = (_, level, cancel) =>
            {
                level(-20, -20);
                started.TrySetResult();
                return Task.Delay(Timeout.Infinite, cancel);
            },
        };
        vm.Refresh();
        vm.TabShown(true);
        vm.Microphone = true;
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        vm.Microphone = false;
        Assert.Equal(0, vm.MicLevel);
    }

    // #959: a source is asked once; a no unticks it, a yes is kept.
    [Fact]
    public async Task A_source_is_asked_the_first_time_and_a_no_unticks_it()
    {
        var kept = new List<string>();
        var vm = new AvTestsViewModel(() => ([Mic], [Speaker]), (_, s, _, _) => Task.FromResult(new AudioRecording(new MicrophoneResult(s, -6, -20, 0, 0), [])),
            (_, _, _, _, _, _) => Task.CompletedTask)
        {
            Consented = kept.Contains,
            Remember = kept.Add,
            Ask = kind => Task.FromResult(kind == "speaker"),
        };
        vm.Microphone = true;
        await Task.Delay(100);
        Assert.False(vm.Microphone);
        vm.Speaker = true;
        await Task.Delay(100);
        Assert.True(vm.Speaker);
        Assert.Equal(["speaker"], kept);
    }
}
