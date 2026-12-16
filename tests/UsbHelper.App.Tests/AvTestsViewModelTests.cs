using UsbHelper.App.AvTest;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.AvTest;

namespace UsbHelper.App.Tests;

public class AvTestsViewModelTests
{
    private static readonly AudioDevice Mic = new("USB Mic", true, default);
    private static readonly AudioDevice Speaker = new("USB Speaker", true, default);

    private static AvTestsViewModel Make(List<string>? played = null, Func<AudioDevice, double, CancellationToken, Task<MicrophoneResult>>? record = null)
    {
        var vm = new AvTestsViewModel(
            () => ([Mic], [Speaker]),
            record ?? ((_, seconds, _) => Task.FromResult(new MicrophoneResult(seconds, -6, -20, 0, 0))),
            (device, _, _) =>
            {
                played?.Add(device.Name);
                return Task.CompletedTask;
            });
        vm.Refresh();
        return vm;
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
    public async Task The_speaker_plays_on_the_chosen_output()
    {
        var played = new List<string>();
        var vm = Make(played);
        vm.Speaker = true;
        await vm.RunAsync(_ => { }, CancellationToken.None);
        Assert.Equal(["USB Speaker"], played);
        Assert.True(vm.ShowsSpeaker);
    }

    [Fact]
    public async Task A_failing_device_is_reported_not_thrown()
    {
        var vm = Make(record: (_, _, _) => throw new InvalidOperationException("denied"));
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
}
