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

    [Fact]
    public async Task The_timed_runs_camera_box_works_once_a_camera_is_chosen_and_offers_its_rates()
    {
        var vm = new AvTestsViewModel(() => ([], []), (_, _, _, _) => throw new NotSupportedException(),
            (_, _, _, _, _, _) => Task.CompletedTask, () => Task.FromResult<IReadOnlyList<CameraDevice>>([Cam]));
        await vm.RefreshCamerasAsync();
        Assert.False(vm.RunCameraPicked);
        Assert.Equal("", vm.RateLabel);
        vm.RunCameraChoice = vm.CameraChoices.Single(choice => choice.Name == "Cam");
        Assert.True(vm.RunCameraPicked);
        Assert.Equal(30, vm.ChosenRate);
        vm.ChosenRate = 15;
        Assert.Equal(15, vm.ChosenRate);
        vm.ChosenMode = vm.CameraModes[1];
        Assert.Equal(60, vm.ChosenRate);
    }

    [Fact]
    public async Task The_timed_run_opens_the_camera_at_the_picked_size_and_rate()
    {
        var opened = new List<CameraMode?>();
        var vm = new AvTestsViewModel(() => ([], []), (_, _, _, _) => throw new NotSupportedException(),
            (_, _, _, _, _, _) => Task.CompletedTask, () => Task.FromResult<IReadOnlyList<CameraDevice>>([Cam]),
            (_, mode, _, _, _) =>
            {
                opened.Add(mode);
                return Task.FromResult(new CameraMeasurement(1280, 720, 150, 10, 15, 0, 70));
            });
        await vm.RefreshCamerasAsync();
        vm.RunCameraChoice = vm.CameraChoices.Single(choice => choice.Name == "Cam");
        vm.ChosenRate = 15;
        await vm.RunAsync(_ => { }, CancellationToken.None);
        Assert.Equal((1280, 720, 15.0), (opened[^1]!.Width, opened[^1]!.Height, opened[^1]!.Rate!.Value));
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
