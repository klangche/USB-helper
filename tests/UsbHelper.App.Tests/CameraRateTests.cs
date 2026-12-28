using UsbHelper.App.ViewModels;
using UsbHelper.Core.AvTest;

namespace UsbHelper.App.Tests;

public class CameraRateTests
{
    private static readonly CameraDevice Cam = new("Cam", CameraDevice.Summarize(
        [new CameraMode(1280, 720, 30), new CameraMode(1280, 720, 15), new CameraMode(640, 480, 60)]), "id");

    [Fact]
    public void A_size_lists_each_of_its_frame_rates_and_stays_equal_when_read_again()
    {
        Assert.Equal([30, 15], Cam.Modes[0].Rates);
        Assert.Equal(Cam.Modes[0], CameraDevice.Summarize([new CameraMode(1280, 720, 15), new CameraMode(1280, 720, 30)])[0]);
        Assert.Equal("1280×720 at 15 fps (native)", (Cam.Modes[0] with { Rate = 15 }).ToString());
    }

    private static readonly CameraDevice Fast = new("Cam", CameraDevice.Summarize(
        [new CameraMode(1920, 1080, 60), new CameraMode(1920, 1080, 50), new CameraMode(1920, 1080, 30), new CameraMode(1280, 720, 15)]), "id");

    [Fact]
    public async Task The_list_holds_sizes_with_their_rates_and_choosing_a_camera_picks_the_first()
    {
        var vm = new AvTestsViewModel(() => ([], []), (_, _, _, _) => throw new NotSupportedException(),
            (_, _, _, _, _, _) => Task.CompletedTask, () => Task.FromResult<IReadOnlyList<CameraDevice>>([Fast]));
        await vm.RefreshCamerasAsync();
        Assert.False(vm.RunCameraPicked);
        vm.RunCameraChoice = vm.CameraChoices.Single(choice => choice.Name == "Cam");
        Assert.True(vm.RunCameraPicked);
        Assert.Equal(["1920×1080 at 60 fps (native)", "1920×1080 at 30 fps (native)", "1280×720 at 15 fps"], vm.CameraModes.Select(mode => mode.ToString()));
        Assert.Equal(vm.CameraModes[0], vm.ChosenMode);
        vm.ChosenMode = vm.CameraModes[1];
        vm.RunCameraChoice = vm.CameraChoices.Single(choice => choice.Name == "None");
        vm.RunCameraChoice = vm.CameraChoices.Single(choice => choice.Name == "Cam");
        Assert.Equal(vm.CameraModes[0], vm.ChosenMode);
    }

    [Fact]
    public async Task The_timed_run_opens_the_camera_at_the_picked_size_and_rate()
    {
        var opened = new List<CameraMode?>();
        var vm = new AvTestsViewModel(() => ([], []), (_, _, _, _) => throw new NotSupportedException(),
            (_, _, _, _, _, _) => Task.CompletedTask, () => Task.FromResult<IReadOnlyList<CameraDevice>>([Fast]),
            (_, mode, _, _, _) =>
            {
                opened.Add(mode);
                return Task.FromResult(new CameraMeasurement(1920, 1080, 300, 10, 30, 0, 40));
            });
        await vm.RefreshCamerasAsync();
        vm.RunCameraChoice = vm.CameraChoices.Single(choice => choice.Name == "Cam");
        vm.ChosenMode = vm.CameraModes[1];
        await vm.RunAsync(_ => { }, CancellationToken.None);
        Assert.Equal((1920, 1080, 30.0), (opened[^1]!.Width, opened[^1]!.Height, opened[^1]!.Rate!.Value));
    }

    [Fact]
    public async Task Switching_to_Preview_lets_the_Duration_views_camera_go()
    {
        var vm = new AvTestsViewModel(() => ([], []), (_, _, _, _) => throw new NotSupportedException(),
            (_, _, _, _, _, _) => Task.CompletedTask, () => Task.FromResult<IReadOnlyList<CameraDevice>>([Cam]),
            (_, _, _, _, _) => Task.FromResult(new CameraMeasurement(1280, 720, 0, 0, 0, 0, 0)));
        await vm.RefreshCamerasAsync();
        vm.RunCameraChoice = vm.CameraChoices.Single(choice => choice.Name == "Cam");
        Assert.True(vm.Camera);
        vm.ShowView("Preview");
        Assert.False(vm.Camera);
        Assert.Null(vm.Preview);
        Assert.False(vm.RunCameraPicked);
    }
}
