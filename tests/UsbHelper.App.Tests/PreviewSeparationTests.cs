using UsbHelper.App.AvTest;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.AvTest;

namespace UsbHelper.App.Tests;

/// <summary>Preview and Duration test share no state, and the speaker bars show only a sound that is playing (#1294).</summary>
public class PreviewSeparationTests
{
    private static readonly AudioDevice Speaker = new("Speakers", true, default);
    private static readonly AudioDevice Mic = new("Mic", false, default);
    private static readonly CameraDevice Cam = new("Cam", [new CameraMode(1920, 1080, 30), new CameraMode(1280, 720, 30)]) { Id = "c" };

    private Action<double, double>? level;

    private AvTestsViewModel Model() => new(() => ([Mic], [Speaker]),
        (_, _, _, _) => Task.FromResult(new AudioRecording(new MicrophoneResult(1, -6, -20, 0, 0), new float[480])),
        (_, _, _, _, meter, cancel) =>
        {
            level = meter;
            meter?.Invoke(-6, -6);
            return Task.Delay(Timeout.Infinite, cancel);
        },
        () => Task.FromResult<IReadOnlyList<CameraDevice>>([Cam]),
        (_, _, _, _, _) => Task.FromResult(new CameraMeasurement(1280, 720, 300, 10, 30, 2, 70)))
    {
        ReadSystemVolume = _ => null,
    };

    private static async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 200 && !done(); i++)
        {
            await Task.Delay(10);
        }
        Assert.True(done());
    }

    [Theory]
    [InlineData("stop")]
    [InlineData("deselect")]
    [InlineData("switch")]
    public async Task TheSpeakerBarsAreEmptyOnceTheSoundEnds(string how)
    {
        var vm = Model();
        vm.Refresh();
        vm.OutputChoice = vm.OutputChoices.Single(choice => choice.Name == "Speakers");
        vm.PlaySoundCommand.Execute(null);
        await Until(() => vm.PlayLevel > 0);
        if (how == "stop")
        {
            vm.PlaySoundCommand.Execute(null);
        }
        else if (how == "deselect")
        {
            vm.OutputChoice = vm.OutputChoices[0];
        }
        else
        {
            vm.ShowView("Duration");
        }
        await Until(() => vm.PlayLevel == 0);
        // A level that was still on its way does not fill the bars again.
        level!(-6, -6);
        Assert.Equal((0, 0), (vm.PlayLevel, vm.PlayLevelRight));
    }

    [Fact]
    public async Task ARunsResultsAndBarsNeverShowInPreview()
    {
        var vm = Model();
        vm.Refresh();
        await vm.RefreshCamerasAsync();
        vm.RunOutputChoice = vm.OutputChoices.Single(choice => choice.Name == "Speakers");
        vm.RunCameraChoice = vm.CameraChoices.Single(choice => choice.Name == "Cam");
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(1.5));
        var run = vm.RunAsync(_ => { }, stop.Token);
        // Switched away while the run still plays: its late results stay with the Duration view.
        vm.ShowView("Preview");
        await run;

        Assert.NotEqual("", vm.RunSpeakerText);
        Assert.Equal(("", "", ""), (vm.PreviewSpeakerText, vm.PreviewCameraText, vm.PreviewMicrophoneText));
        Assert.Equal((0, 0), (vm.PlayLevel, vm.PlayLevelRight));
        Assert.Equal((0, 0), (vm.MicLevel, vm.MicLevelRight));
        Assert.All([vm.FpsAverage, vm.FpsMin, vm.FpsMax, vm.FpsDropped, vm.FpsWorstGap], value => Assert.Equal("n/a", value));
        Assert.False(vm.Camera || vm.Speaker || vm.Microphone || vm.CameraLost || vm.MicrophoneDenied);
        Assert.Null(vm.Preview);
    }

    [Fact]
    public async Task EachViewHasItsOwnRecording()
    {
        var vm = Model();
        vm.Refresh();
        vm.InputChoice = vm.InputChoices.Single(choice => choice.Name == "Mic");
        vm.RecordCommand.Execute(null);
        await Until(() => vm.HasRecording && !vm.IsRecording);
        vm.ShowView("Duration");
        Assert.False(vm.HasRecording);
        Assert.Null(vm.RecordingWav());
        vm.ShowView("Preview");
        Assert.True(vm.HasRecording);
    }

    [Fact]
    public async Task EachViewKeepsItsOwnResultsAndResolution()
    {
        var vm = Model();
        vm.Refresh();
        await vm.RefreshCamerasAsync();
        vm.CameraChoice = vm.CameraChoices.Single(choice => choice.Name == "Cam");
        vm.ChosenMode = vm.CameraModes[1];
        vm.OutputChoice = vm.OutputChoices.Single(choice => choice.Name == "Speakers");
        using (var stop = new CancellationTokenSource(TimeSpan.FromSeconds(1.5)))
        {
            vm.ShowView("Duration");
            vm.RunCameraChoice = vm.CameraChoices.Single(choice => choice.Name == "Cam");
            vm.RunOutputChoice = vm.OutputChoices.Single(choice => choice.Name == "Speakers");
            Assert.Equal(vm.CameraModes[0], vm.ChosenMode);
            await vm.RunAsync(_ => { }, stop.Token);
        }
        var run = vm.RunSpeakerText;
        Assert.NotEqual("", run);

        vm.ShowView("Preview");
        Assert.Equal(vm.CameraModes[1], vm.ChosenMode);
        // A Preview Play leaves the run's result where it is.
        vm.OutputChoice = vm.OutputChoices.Single(choice => choice.Name == "Speakers");
        vm.PlaySoundCommand.Execute(null);
        vm.PlaySoundCommand.Execute(null);
        Assert.Equal(run, vm.RunSpeakerText);
    }
}
