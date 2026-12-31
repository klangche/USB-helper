using UsbHelper.App.AvTest;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.AvTest;
using UsbHelper.Core.Detection;

namespace UsbHelper.App.Tests;

public class AvTestsViewModelTests
{
    private static readonly AudioDevice Mic = new("USB Mic", true, default);
    private static readonly AudioDevice Speaker = new("USB Speaker", true, default);

    // Play recording shows how far it has come (owner 2026-12-25).
    [Fact]
    public async Task Play_recording_shows_its_progress()
    {
        var stop = new TaskCompletionSource();
        var vm = new AvTestsViewModel(() => ([Mic], [Speaker]),
            (_, seconds, _, _) => Task.FromResult(new AudioRecording(new MicrophoneResult(seconds, -6, -20, 0, 0), new float[AudioDevices.SampleRate * 2])),
            (_, _, _, _, level, _) =>
            {
                level?.Invoke(0.5, 0.5);
                return stop.Task;
            });
        vm.Refresh();
        vm.RecordCommand.Execute(null);
        for (var wait = 0; !vm.HasRecording && wait < 300; wait++)
        {
            await Task.Delay(100);
        }
        vm.PlayRecordingCommand.Execute(null);
        Assert.True(vm.PlayingRecordingNow);
        Assert.EndsWith(" / 0:02", vm.PlayProgressText);
        stop.SetResult();
        for (var wait = 0; vm.PlayingRecordingNow && wait < 300; wait++)
        {
            await Task.Delay(100);
        }
        Assert.False(vm.PlayingRecordingNow);
    }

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

    private static string Strings() => UsbHelper.App.Resources.Strings.TestsWarnSilent;

    private static readonly CameraDevice Cam = new("Cam", [new CameraMode(1280, 720, 30)], "id-1");

    private static AvTestsViewModel CameraMake(Func<Task<IReadOnlyList<CameraDevice>>> cameras, Func<Action<CameraPreview>?, CancellationToken, Task> session) =>
        new(() => ([], []), (_, s, _, _) => Task.FromResult(new AudioRecording(new MicrophoneResult(s, -6, -20, 0, 0), [0.1f])),
            (_, _, _, _, _, _) => Task.CompletedTask, cameras,
            async (_, _, _, preview, cancel) =>
            {
                await session(preview, cancel);
                return new CameraMeasurement(1280, 720, 30, 1, 30, 0, 40);
            })
        { LostAfter = TimeSpan.FromMilliseconds(100) };

    private static async Task Until(Func<bool> done)
    {
        for (var wait = 0; !done() && wait < 300; wait++)
        {
            await Task.Delay(100);
        }
        Assert.True(done());
    }

    // #1381: a camera that only goes below 720p is not opened, and the window says why.
    [Fact]
    public async Task A_camera_below_720p_is_not_tested()
    {
        var low = new CameraDevice("Low", [new CameraMode(640, 480, 30)], "low");
        var opened = 0;
        var vm = CameraMake(() => Task.FromResult<IReadOnlyList<CameraDevice>>([low]), (_, _) =>
        {
            Interlocked.Increment(ref opened);
            return Task.CompletedTask;
        });
        await vm.RefreshCamerasAsync();
        vm.Camera = true;
        vm.TabShown(true);
        await Task.Delay(300);
        Assert.Equal(0, opened);
        Assert.Contains("too low to test", vm.NoPictureText);
        Assert.Equal("Too low to test", vm.ModeLabel);
        Assert.False(vm.ShowsModes);
        vm.TabShown(false);
    }

    // #1381: before the camera's sizes are read, the picker says so instead of standing empty.
    [Fact]
    public async Task A_camera_with_no_sizes_read_says_so()
    {
        var vm = CameraMake(() => Task.FromResult<IReadOnlyList<CameraDevice>>([new CameraDevice("New", [], "new")]), (_, _) => Task.CompletedTask);
        await vm.RefreshCamerasAsync();
        vm.Camera = true;
        Assert.Equal("Sizes not read yet", vm.ModeLabel);
    }

    // #1190: pictures stop because the camera was unplugged: it is said so, and the message stays until the camera is
    // chosen again (owner 2026-12-28).
    [Fact]
    public async Task An_unplugged_camera_stays_lost_until_the_camera_is_chosen_again()
    {
        var plugged = true;
        var opened = 0;
        var vm = CameraMake(
            () => Task.FromResult<IReadOnlyList<CameraDevice>>(plugged ? [Cam] : []),
            async (preview, cancel) =>
            {
                Interlocked.Increment(ref opened);
                preview!(new CameraPreview(2, 2, new byte[16]));
                await Task.Delay(Timeout.Infinite, cancel);
            });
        await vm.RefreshCamerasAsync();
        var log = new List<string>();
        vm.Log = log.Add;
        vm.Camera = true;
        plugged = false;
        vm.TabShown(true);
        await Until(() => vm.CameraLost);
        Assert.Contains("Camera lost", vm.NoPictureText);
        Assert.Null(vm.Preview);
        Assert.Single(log, line => line.Contains("camera lost", StringComparison.Ordinal));
        plugged = true;
        vm.TabShown(false);
        vm.TabShown(true);
        await Task.Delay(300);
        Assert.True(vm.CameraLost);
        Assert.Equal(1, opened);
        vm.Camera = false;
        Assert.False(vm.CameraLost);
        vm.Camera = true;
        await Until(() => opened == 2);
        vm.TabShown(false);
    }

    // #1190: on Linux the session just ends when the camera is pulled.
    [Fact]
    public async Task A_session_that_ends_because_the_camera_is_gone_says_it_is_lost()
    {
        var plugged = true;
        var vm = CameraMake(
            () => Task.FromResult<IReadOnlyList<CameraDevice>>(plugged ? [Cam] : []),
            (preview, _) =>
            {
                preview!(new CameraPreview(2, 2, new byte[16]));
                plugged = false;
                return Task.CompletedTask;
            });
        await vm.RefreshCamerasAsync();
        vm.Camera = true;
        vm.TabShown(true);
        await Until(() => vm.CameraLost);
        Assert.Null(vm.Preview);
        vm.TabShown(false);
    }

    // #1190: a second camera of the same model is never swapped in for the one that was unplugged.
    [Fact]
    public async Task Unplugging_one_of_two_cameras_of_the_same_name_does_not_switch_to_the_other()
    {
        var twin = Cam with { Id = "id-2" };
        IReadOnlyList<CameraDevice> listed = [Cam, twin];
        var vm = CameraMake(() => Task.FromResult(listed), (_, _) => Task.CompletedTask);
        await vm.RefreshCamerasAsync();
        vm.Camera = true;
        listed = [twin];
        await vm.RefreshCamerasAsync();
        Assert.Equal("id-1", vm.ChosenCamera!.Id);
    }

    // #1190: unplugged during a timed test: the result says so instead of passing off the part that was measured.
    [Fact]
    public async Task A_camera_unplugged_during_a_test_is_reported_and_warned()
    {
        var plugged = true;
        var vm = CameraMake(
            () => Task.FromResult<IReadOnlyList<CameraDevice>>(plugged ? [Cam] : []),
            (preview, _) =>
            {
                preview!(new CameraPreview(2, 2, new byte[16]));
                plugged = false;
                throw new InvalidOperationException("gone");
            });
        await vm.RefreshCamerasAsync();
        vm.Camera = true;
        await vm.RunAsync(_ => { }, CancellationToken.None);
        Assert.Contains("Cam: camera lost", vm.CameraText);
        Assert.Contains(("Cam", UsbHelper.App.Resources.Strings.TestsWarnCameraLost), vm.Warnings);
    }

    // Cameras, microphones and speakers plugged in or out show in the lists while the tab is shown, with no restart.
    [Fact]
    public async Task The_lists_follow_plug_and_unplug_and_an_unplugged_device_is_let_go()
    {
        IReadOnlyList<CameraDevice> cameras = [];
        IReadOnlyList<AudioDevice> inputs = [Mic], outputs = [Speaker];
        var vm = new AvTestsViewModel(() => (inputs, outputs), (_, s, _, _) => Task.FromResult(new AudioRecording(new MicrophoneResult(s, -6, -20, 0, 0), [0.1f])),
            (_, _, _, _, _, _) => Task.CompletedTask, () => Task.FromResult(cameras))
        {
            Monitor = (_, _, cancel) => Task.Delay(Timeout.Infinite, cancel),
            DeviceCheckEvery = TimeSpan.FromMilliseconds(50),
        };
        vm.TabShown(true);
        vm.InputChoice = Mic;
        vm.OutputChoice = Speaker;
        cameras = [Cam];
        await Until(() => vm.CameraChoices.Contains(Cam));
        var headset = new AudioDevice("Headset", false, default);
        inputs = [headset];
        outputs = [headset];
        await Until(() => vm.OutputChoices.Contains(headset));
        Assert.Contains(headset, vm.InputChoices);
        Assert.False(vm.Microphone);
        Assert.False(vm.Speaker);
        cameras = [];
        await Until(() => vm.CameraChoices.Count == 1);
        vm.TabShown(false);
    }

    // Unplugged while the tab was hidden: the choice is let go, not moved to another device.
    [Fact]
    public void A_device_unplugged_while_the_tab_is_hidden_is_not_swapped_for_another()
    {
        IReadOnlyList<AudioDevice> inputs = [Mic], outputs = [Speaker];
        var vm = new AvTestsViewModel(() => (inputs, outputs), (_, s, _, _) => Task.FromResult(new AudioRecording(new MicrophoneResult(s, -6, -20, 0, 0), [0.1f])),
            (_, _, _, _, _, _) => Task.CompletedTask);
        vm.Refresh();
        vm.OutputChoice = Speaker;
        outputs = [new AudioDevice("Headset", true, default)];
        vm.Refresh();
        Assert.False(vm.Speaker);
    }

    // With a second camera of the same name, the unplugged one still opens again when it is back.
    [Fact]
    public async Task A_replugged_camera_opens_again_beside_a_namesake()
    {
        var twin = Cam with { Id = "id-2" };
        IReadOnlyList<CameraDevice> listed = [Cam];
        var opened = 0;
        var vm = CameraMake(() => Task.FromResult(listed), async (preview, cancel) =>
        {
            if (!listed.Contains(Cam))
            {
                throw new InvalidOperationException("gone");
            }
            Interlocked.Increment(ref opened);
            preview!(new CameraPreview(2, 2, new byte[16]));
            await Task.Delay(Timeout.Infinite, cancel);
        });
        vm.Monitor = (_, _, cancel) => Task.Delay(Timeout.Infinite, cancel);
        vm.DeviceCheckEvery = TimeSpan.FromMilliseconds(50);
        await vm.RefreshCamerasAsync();
        vm.Camera = true;
        vm.TabShown(true);
        await Until(() => opened >= 1);
        listed = [Cam, twin];
        await Until(() => vm.Cameras.Count == 2);
        listed = [twin];
        await Until(() => vm.CameraLost);
        var before = opened;
        listed = [Cam, twin];
        await Task.Delay(300);
        Assert.Equal(before, opened);
        Assert.Equal("id-1", vm.ChosenCamera!.Id);
        vm.TabShown(false);
    }

    // Every round of a test measures the camera again; its list of sizes is logged once for the whole test.
    [Fact]
    public async Task Each_round_measures_anew_and_the_sizes_are_logged_once()
    {
        var fps = 17.0;
        var vm = new AvTestsViewModel(() => ([], []), (_, s, _, _) => Task.FromResult(new AudioRecording(new MicrophoneResult(s, -6, -20, 0, 0), [0.1f])),
            (_, _, _, _, _, _) => Task.CompletedTask, () => Task.FromResult<IReadOnlyList<CameraDevice>>([Cam]),
            (_, _, _, _, _) => Task.FromResult(new CameraMeasurement(1280, 720, 90, 4.9, fps++, 0, 40)));
        await vm.RefreshCamerasAsync();
        vm.Camera = true;
        var log = new List<string>();
        vm.NewTest();
        await vm.RunAsync(log.Add, CancellationToken.None, another: true);
        await vm.RunAsync(log.Add, CancellationToken.None);
        Assert.Single(log, line => line == AvTestsViewModel.DescribeCamera(Cam));
        Assert.Contains(log, line => line.Contains(17.0.ToString("0.0", System.Globalization.CultureInfo.CurrentCulture)));
        Assert.Contains(log, line => line.Contains(18.0.ToString("0.0", System.Globalization.CultureInfo.CurrentCulture)));
    }

    // A test with a target opens the camera once for the whole of it, and Stop keeps what was measured.
    [Fact]
    public async Task The_camera_stays_open_for_the_target_time_and_Stop_keeps_the_result()
    {
        var seconds = 0.0;
        var vm = new AvTestsViewModel(() => ([], []), (_, s, _, _) => Task.FromResult(new AudioRecording(new MicrophoneResult(s, -6, -20, 0, 0), [0.1f])),
            (_, _, _, _, _, _) => Task.CompletedTask, () => Task.FromResult<IReadOnlyList<CameraDevice>>([Cam]),
            async (_, _, asked, _, cancel) =>
            {
                seconds = asked;
                await Task.Delay(Timeout.Infinite, cancel).ContinueWith(_ => { }, TaskScheduler.Default);
                return new CameraMeasurement(1280, 720, 90, 3, 30, 0, 40);
            });
        vm.RemainingSeconds = () => 600;
        await vm.RefreshCamerasAsync();
        vm.Camera = true;
        using var stop = new CancellationTokenSource();
        var run = vm.RunAsync(_ => { }, stop.Token);
        await Until(() => seconds > 0);
        stop.Cancel();
        await run;
        Assert.Equal(600, seconds);
        Assert.Contains("1280×720 delivered", vm.CameraText);
    }

    // Stopped while both run: the camera's and the speaker's results are both kept.
    [Fact]
    public async Task Stop_keeps_what_the_speaker_played_too()
    {
        var playing = false;
        var vm = new AvTestsViewModel(() => ([], [Speaker]), (_, s, _, _) => Task.FromResult(new AudioRecording(new MicrophoneResult(s, -6, -20, 0, 0), [0.1f])),
            async (_, _, _, _, _, cancel) =>
            {
                playing = true;
                await Task.Delay(Timeout.Infinite, cancel);
            });
        vm.Refresh();
        vm.Speaker = true;
        vm.RemainingSeconds = () => 600;
        using var stop = new CancellationTokenSource();
        var run = vm.RunAsync(_ => { }, stop.Token);
        await Until(() => playing);
        await Task.Delay(1100);
        stop.Cancel();
        await run;
        Assert.Contains("USB Speaker", vm.SpeakerText);
    }

    // A camera that goes quiet and is no longer listed is lost at once, not after the long wait a slow camera gets. The
    // warning stays until the panel's Clear takes the camera off the list, or pictures come again.
    [Fact]
    public async Task An_unlisted_quiet_camera_is_lost_quickly_and_Clear_takes_the_warning_away()
    {
        var plugged = true;
        var vm = CameraMake(
            () => Task.FromResult<IReadOnlyList<CameraDevice>>(plugged ? [Cam] : []),
            async (preview, cancel) =>
            {
                if (!plugged)
                {
                    throw new InvalidOperationException("gone");
                }
                preview!(new CameraPreview(2, 2, new byte[16]));
                plugged = false;
                await Task.Delay(Timeout.Infinite, cancel);
            });
        vm.LostAfter = TimeSpan.FromMinutes(5);
        vm.GoneAfter = TimeSpan.FromMilliseconds(100);
        await vm.RefreshCamerasAsync();
        vm.Camera = true;
        vm.TabShown(true);
        await Until(() => vm.CameraLost);
        Assert.True(vm.ShowsLostWarning);
        vm.DisconnectedCleared("Mouse was on port 2", 1);
        Assert.True(vm.ShowsLostWarning);
        // Cleared from another tab: the warning does not come back with the tab.
        vm.TabShown(false);
        vm.DisconnectedCleared("Cam was on port 1", 1);
        vm.TabShown(true);
        await Until(() => vm.CameraLost);
        Assert.False(vm.ShowsLostWarning);
        vm.TabShown(false);
    }

    // A dropout that comes and goes leaves a line in the live log.
    [Fact]
    public async Task A_stall_in_the_pictures_is_written_in_the_log()
    {
        var vm = CameraMake(
            () => Task.FromResult<IReadOnlyList<CameraDevice>>([Cam]),
            async (preview, cancel) =>
            {
                preview!(new CameraPreview(2, 2, new byte[16]));
                await Task.Delay(200, cancel);
                preview(new CameraPreview(2, 2, new byte[16]));
                await Task.Delay(Timeout.Infinite, cancel);
            });
        vm.LostAfter = TimeSpan.FromMinutes(5);
        vm.StallAfter = TimeSpan.FromMilliseconds(100);
        var log = new List<string>();
        vm.Log = log.Add;
        await vm.RefreshCamerasAsync();
        vm.Camera = true;
        vm.TabShown(true);
        await Until(() => log.Any(line => line.Contains("no picture for", StringComparison.Ordinal)));
        Assert.False(vm.CameraLost);
        vm.TabShown(false);
    }

    // A camera that sends another size than the chosen one is said so.
    [Fact]
    public async Task Another_size_than_chosen_is_said()
    {
        var vm = CameraMake(
            () => Task.FromResult<IReadOnlyList<CameraDevice>>([Cam]),
            async (preview, cancel) =>
            {
                preview!(new CameraPreview(2, 2, new byte[16]) { CameraWidth = 640, CameraHeight = 480 });
                await Task.Delay(Timeout.Infinite, cancel);
            });
        await vm.RefreshCamerasAsync();
        vm.Camera = true;
        vm.TabShown(true);
        await Until(() => vm.SizeNote.Contains("640×480", StringComparison.Ordinal));
        vm.TabShown(false);
    }

    // A slow camera stays listed: its silence is not a loss until the long wait is over.
    [Fact]
    public async Task A_slow_camera_that_is_still_listed_is_not_called_lost()
    {
        var vm = CameraMake(
            () => Task.FromResult<IReadOnlyList<CameraDevice>>([Cam]),
            async (preview, cancel) =>
            {
                preview!(new CameraPreview(2, 2, new byte[16]));
                await Task.Delay(Timeout.Infinite, cancel);
            });
        vm.LostAfter = TimeSpan.FromMinutes(5);
        vm.GoneAfter = TimeSpan.FromMilliseconds(100);
        await vm.RefreshCamerasAsync();
        vm.Camera = true;
        vm.TabShown(true);
        await Task.Delay(1000);
        Assert.False(vm.CameraLost);
        vm.TabShown(false);
    }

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
        await opened.Task.WaitAsync(TimeSpan.FromSeconds(30));
        vm.TabShown(false);
        await closed.Task.WaitAsync(TimeSpan.FromSeconds(30));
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
        vm.Speaker = true;
        await vm.RunAsync(_ => { }, CancellationToken.None);
        Assert.Contains("computer itself was busy", vm.SpeakerText);
        Assert.Contains(("USB Speaker", UsbHelper.App.Resources.Strings.TestsWarnComputerBusy), vm.Warnings);
    }

    [Fact]
    public async Task A_quiet_computer_adds_nothing()
    {
        var readings = new Queue<CpuTimes?>([new CpuTimes(0, 0), new CpuTimes(100, 1000)]);
        var vm = Make();
        vm.Cpu = () => readings.Count > 0 ? readings.Dequeue() : null;
        vm.MinLoadSeconds = 0;
        vm.Speaker = true;
        await vm.RunAsync(_ => { }, CancellationToken.None);
        Assert.DoesNotContain("busy", vm.SpeakerText);
    }

    [Fact]
    public void The_default_device_is_chosen()
    {
        var vm = Make();
        Assert.Equal(Mic, vm.Input);
        Assert.Equal(Speaker, vm.Output);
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
    public async Task A_refused_camera_is_said_and_not_opened_again_during_the_run()
    {
        var camera = new CameraDevice("BRIO", [new CameraMode(1920, 1080, 60)]);
        var opened = 0;
        var vm = new AvTestsViewModel(() => ([], []), (_, s, _, _) => Task.FromResult(new AudioRecording(new MicrophoneResult(s, -6, -20, 0, 0), [])),
            (_, _, _, _, _, _) => Task.CompletedTask, () => Task.FromResult<IReadOnlyList<CameraDevice>>([camera]),
            (_, _, _, _, _) =>
            {
                opened++;
                return Task.FromException<CameraMeasurement>(DeviceAccess.Denied(DeviceAccess.Camera));
            });
        vm.RemainingSeconds = () => 60;
        vm.Camera = true;
        await vm.RunAsync(_ => { }, CancellationToken.None);
        Assert.Equal(1, opened);
        Assert.True(vm.CameraBlockedByWindows);
        Assert.Equal(UsbHelper.App.Resources.Strings.TestsCameraDeniedByWindows, vm.NoPictureText);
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
        Assert.Equal([(1920, 1080), (1600, 896), (1280, 720)], vm.CameraModes.Select(mode => (mode.Width, mode.Height)));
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
        await started.Task.WaitAsync(TimeSpan.FromSeconds(30));
        vm.Microphone = false;
        Assert.Equal(0, vm.MicLevel);
    }

    // Minimized, the microphone is let go; it listens again when the window is back.
    [Fact]
    public async Task A_minimized_window_stops_the_microphone_bars()
    {
        var listening = 0;
        var vm = new AvTestsViewModel(() => ([Mic], [Speaker]), (_, s, _, _) => Task.FromResult(new AudioRecording(new MicrophoneResult(s, -6, -20, 0, 0), [])),
            (_, _, _, _, _, _) => Task.CompletedTask)
        {
            Monitor = async (_, _, cancel) =>
            {
                Interlocked.Increment(ref listening);
                try
                {
                    await Task.Delay(Timeout.Infinite, cancel);
                }
                finally
                {
                    Interlocked.Decrement(ref listening);
                }
            },
        };
        vm.Refresh();
        vm.TabShown(true);
        vm.Microphone = true;
        await Until(() => listening == 1);
        vm.WindowMinimized(true);
        await Until(() => listening == 0);
        vm.WindowMinimized(false);
        await Until(() => listening == 1);
        vm.TabShown(false);
    }

    // #963: the full test never records, the microphone is only a live meter; the speaker plays the test sound.
    [Fact]
    public async Task The_full_test_skips_the_microphone()
    {
        var recorded = false;
        var vm = Make(record: (_, seconds, _, _) =>
        {
            recorded = true;
            return Task.FromResult(new AudioRecording(new MicrophoneResult(seconds, -6, -20, 0, 0), [0.1f]));
        });
        vm.Microphone = true;
        vm.Speaker = true;
        await vm.RunAsync(_ => { }, CancellationToken.None);
        Assert.False(recorded);
        Assert.Equal("", vm.MicrophoneText);
    }

    // Record starts a recording; pressed again it stops and keeps it. Nothing plays by itself: Play recording does.
    [Fact]
    public async Task Record_then_stop_keeps_the_recording_and_Play_recording_plays_it()
    {
        var played = new TaskCompletionSource<string>();
        var vm = new AvTestsViewModel(() => ([Mic], [Speaker]),
            async (_, _, _, cancel) =>
            {
                try
                {
                    await Task.Delay(Timeout.Infinite, cancel);
                }
                catch (OperationCanceledException)
                {
                }
                return new AudioRecording(new MicrophoneResult(1, -6, -20, 0, 0), [0.1f, 0.2f]);
            },
            (device, samples, _, _, _, _) =>
            {
                played.TrySetResult(samples == null ? device.Name : $"{device.Name} recording");
                return Task.CompletedTask;
            });
        vm.Refresh();
        vm.RecordCommand.Execute(null);
        Assert.Equal(UsbHelper.App.Resources.Strings.TestsRecordStop, vm.RecordLabel);
        vm.RecordCommand.Execute(null);
        for (var wait = 0; !vm.HasRecording && wait < 300; wait++)
        {
            await Task.Delay(100);
        }
        Assert.True(vm.HasRecording);
        Assert.False(played.Task.IsCompleted);
        vm.PlayRecordingCommand.Execute(null);
        Assert.Equal("USB Speaker recording", await played.Task.WaitAsync(TimeSpan.FromSeconds(30)));
    }

    private AvTestsViewModel Recorder(Func<AudioDevice, float[]?, CancellationToken, Task> played)
    {
        var vm = new AvTestsViewModel(() => ([Mic], [Speaker]),
            async (_, _, _, cancel) =>
            {
                try
                {
                    await Task.Delay(Timeout.Infinite, cancel);
                }
                catch (OperationCanceledException)
                {
                }
                return new AudioRecording(new MicrophoneResult(1, -6, -20, 0, 0), [0.1f, 0.2f]);
            },
            (device, samples, _, _, _, cancel) => played(device, samples, cancel));
        vm.Refresh();
        return vm;
    }

    // Record opens the popup; Cancel in it throws the recording away: nothing is played back.
    [Fact]
    public async Task Cancelling_a_recording_plays_nothing_and_the_popup_is_raised()
    {
        var plays = 0;
        var vm = Recorder((_, _, _) =>
        {
            plays++;
            return Task.CompletedTask;
        });
        var popups = 0;
        vm.RecordPopup = () => popups++;
        vm.RecordCommand.Execute(null);
        Assert.Equal(1, popups);
        Assert.True(vm.IsRecording);
        vm.CancelRecording();
        for (var wait = 0; vm.IsRecording && wait < 100; wait++)
        {
            await Task.Delay(50);
        }
        Assert.False(vm.IsRecording);
        Assert.Equal(0, plays);
    }

    // The speaker's own quick test plays the test sound.
    [Fact]
    public async Task Play_sound_plays_the_test_sound_on_the_chosen_speaker()
    {
        var played = new TaskCompletionSource<string>();
        var vm = Recorder((device, samples, _) =>
        {
            played.TrySetResult(samples == null ? device.Name : "recording");
            return Task.CompletedTask;
        });
        vm.PlaySoundCommand.Execute(null);
        Assert.Equal("USB Speaker", await played.Task.WaitAsync(TimeSpan.FromSeconds(30)));
    }
}
