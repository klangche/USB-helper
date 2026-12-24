namespace UsbHelper.Detection.Linux.Tests;

public class LinuxSystemTests
{
    [Fact]
    public void CpuTimeLeavesOutIdleAndIoWaitAndCountsGuestOnce() =>
        Assert.Equal((31UL, 76UL), LinuxCpuLoad.Parse("cpu  10 1 5 40 5 2 3 10 4 0"));

    [Theory]
    [InlineData(null)]
    [InlineData("cpu0 1 2 3 4 5")]
    [InlineData("cpu  1 2 x 4 5")]
    public void AnUnreadableCpuLineIsUnknown(string? line) => Assert.Null(LinuxCpuLoad.Parse(line));

    [Fact]
    public void SinksAreReadWithTheirDescriptionAndVolume()
    {
        var text = "Sink #52\n\tState: RUNNING\n\tName: alsa_output.usb-1\n\tDescription: Room Speaker Analog Stereo\n"
            + "\tVolume: front-left: 42341 /  65% / -11.35 dB,   front-right: 42341 /  65% / -11.35 dB\n\tBase Volume: 65536 / 100%\n"
            + "Sink #53\n\tName: null\n\tDescription: Dummy\n";

        Assert.Equal(
            [new LinuxVolume.Sink("alsa_output.usb-1", "Room Speaker Analog Stereo", 0.65), new LinuxVolume.Sink("null", "Dummy", null)],
            LinuxVolume.Parse(text));
    }
}
