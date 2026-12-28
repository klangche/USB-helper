namespace UsbHelper.Detection.MacOS.Tests;

public class MacAudioDescriptorsTests
{
    // The helper failing, however it fails, only means no descriptor: the app shows the neutral sound icon.
    [Theory]
    [InlineData("exit 1")]
    [InlineData("kill -SEGV $$")]
    [InlineData("echo not-base64!")]
    public void AFailingHelperGivesNoDescriptor(string script)
    {
        if (OperatingSystem.IsWindows()) return;
        Assert.Null(MacAudioDescriptors.Run("/bin/sh", ["-c", script]));
    }

    [Fact]
    public void TheHelpersBytesAreRead()
    {
        if (OperatingSystem.IsWindows()) return;
        Assert.Equal([9, 2, 9, 0], MacAudioDescriptors.Run("/bin/sh", ["-c", "printf CQIJAA=="])!);
    }

    // The IOUSBLib call on a real macOS, against whatever USB devices the machine has (also a CI runner's virtual ones):
    // a wrong interface id or table place would crash or give something that is no configuration descriptor.
    [Fact]
    public void TheDescriptorCallWorksOnThisMac()
    {
        if (!OperatingSystem.IsMacOS()) return;
        var devices = 0;
        var descriptors = new List<byte[]>();
        Assert.Equal(0, IoKit.IOServiceGetMatchingServices(0, IoKit.IOServiceMatching("IOUSBHostDevice"), out var iterator));
        for (var device = IoKit.IOIteratorNext(iterator); device != 0; device = IoKit.IOIteratorNext(iterator))
        {
            devices++;
            Assert.Equal(0, IoKit.IORegistryEntryGetRegistryEntryID(device, out var id));
            if (IoKit.ConfigurationDescriptorOf(id) is { } descriptor)
            {
                descriptors.Add(descriptor);
            }
            IoKit.IOObjectRelease(device);
        }
        IoKit.IOObjectRelease(iterator);

        Assert.All(descriptors, descriptor =>
        {
            Assert.Equal(2, descriptor[1]); // CONFIGURATION
            Assert.Equal(descriptor.Length, descriptor[2] | (descriptor[3] << 8));
        });
        // A machine with USB devices must give at least one, or the call does not work.
        Assert.True(devices == 0 || descriptors.Count > 0, $"{devices} USB devices, no descriptor");
        Console.WriteLine($"USB devices: {devices}, descriptors read: {descriptors.Count}");
    }
}
