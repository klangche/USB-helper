using System.Runtime.InteropServices;
using UsbHelper.Core.Detection;

namespace UsbHelper.Detection.Linux.Tests;

public sealed class LinuxComputerIdentityTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("usbh-dmi-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private ComputerIdentity Read(Architecture architecture, string cpuInfo)
    {
        var file = Path.Combine(_root, "cpuinfo");
        File.WriteAllText(file, cpuInfo);
        return LinuxComputerIdentity.Read(_root, file, architecture, "box");
    }

    [Theory]
    [InlineData("GenuineIntel", "linux-intel")]
    [InlineData("AuthenticAMD", "linux-amd")]
    [InlineData("Other", null)]
    public void TheProcessorVendorPicksThePlatform(string vendor, string? platform)
    {
        var dmi = Directory.CreateDirectory(Path.Combine(_root, "class", "dmi", "id")).FullName;
        File.WriteAllText(Path.Combine(dmi, "sys_vendor"), "LENOVO\n");
        File.WriteAllText(Path.Combine(dmi, "product_name"), "21CB\n");

        var identity = Read(Architecture.X64, $"processor\t: 0\nvendor_id\t: {vendor}\nmodel name\t: Some CPU @ 2.0GHz\n");

        Assert.Equal(new ComputerIdentity("LENOVO", "21CB", "Some CPU @ 2.0GHz", platform, "box"), identity);
    }

    [Fact]
    public void AnArmComputerWithoutFirmwareValuesHasOnlyItsPlatform() =>
        Assert.Equal(new ComputerIdentity(null, null, null, "linux-arm", "box"), Read(Architecture.Arm64, "processor\t: 0\n"));
}
