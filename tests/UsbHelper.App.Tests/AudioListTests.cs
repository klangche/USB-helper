using UsbHelper.App.AvTest;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.AvTest;

namespace UsbHelper.App.Tests;

public class AudioListTests
{
    // Runs the real audio library on each CI system, from the same kind of thread as the window on Windows.
    [Fact]
    public void The_system_can_be_asked_for_its_audio_devices_from_the_window_thread()
    {
        if (!OperatingSystem.IsWindows() && !OperatingSystem.IsMacOS())
        {
            return;
        }
        Exception? failed = null;
        var thread = new Thread(() =>
        {
            try
            {
                AudioDevices.List();
            }
            catch (Exception ex)
            {
                failed = ex;
            }
        });
        if (OperatingSystem.IsWindows())
        {
            thread.SetApartmentState(ApartmentState.STA);
        }
        thread.Start();
        thread.Join();
        Assert.Null(failed);
    }

    [Fact]
    public void A_list_that_cannot_be_read_says_why_and_clears_when_it_can()
    {
        var broken = true;
        var speaker = new AudioDevice("Speaker", true, default!);
        var vm = new AvTestsViewModel(() => broken ? throw new InvalidOperationException("no audio service") : ([], [speaker]),
            (_, s, _, _) => Task.FromResult(new AudioRecording(new MicrophoneResult(s, -6, -20, 0, 0), [])),
            (_, _, _, _, _, _) => Task.CompletedTask);
        vm.Refresh();
        Assert.Contains("no audio service", vm.AudioProblem);
        broken = false;
        vm.Refresh();
        Assert.False(vm.HasAudioProblem);
    }
}
