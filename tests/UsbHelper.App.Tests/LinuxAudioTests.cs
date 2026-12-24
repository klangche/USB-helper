namespace UsbHelper.App.Tests;

public class LinuxAudioTests
{
    [Theory]
    [InlineData("Monitor of Built-in Audio Analog Stereo", true)]
    [InlineData("Studio Monitor Microphone", false)]
    public void TheCopyOfAnOutputIsNoMicrophone(string name, bool monitor) =>
        Assert.Equal(monitor, UsbHelper.App.AvTest.AudioDevices.IsMonitor(name));
}
