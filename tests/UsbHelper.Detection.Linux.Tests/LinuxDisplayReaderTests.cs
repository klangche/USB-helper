using System.Text;
using UsbHelper.Core.Detection;

namespace UsbHelper.Detection.Linux.Tests;

public sealed class LinuxDisplayReaderTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("usbh-drm-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private void Connector(string name, string status, string enabled, byte[]? edid = null)
    {
        var folder = Directory.CreateDirectory(Path.Combine(_root, "class", "drm", name)).FullName;
        File.WriteAllText(Path.Combine(folder, "status"), status + "\n");
        File.WriteAllText(Path.Combine(folder, "enabled"), enabled + "\n");
        File.WriteAllBytes(Path.Combine(folder, "edid"), edid ?? []);
    }

    [Fact]
    public void OnlyConnectedAndEnabledConnectorsAreMonitors()
    {
        var edid = new byte[128];
        new byte[] { 0, 0, 0, 0xFC, 0 }.CopyTo(edid, 72);
        Encoding.ASCII.GetBytes("DELL U2723QE\n").CopyTo(edid, 77);
        Connector("card1-eDP-1", "connected", "enabled");
        Connector("card1-HDMI-A-1", "connected", "enabled", edid);
        Connector("card1-DP-1", "disconnected", "disabled");
        Connector("card1-DP-2", "connected", "disabled");
        Connector("card1-Writeback-1", "connected", "enabled");

        var monitors = LinuxDisplayReader.ReadMonitors(_root)!;

        Assert.Equal([("card1-HDMI-A-1", "DELL U2723QE", MonitorOutput.Hdmi), ("card1-eDP-1", null, MonitorOutput.Internal)],
            monitors.Select(m => (m.Id, m.Name, m.Output)));
    }

    [Fact]
    public void ADisplayLinkMonitorIsIndirect()
    {
        if (OperatingSystem.IsWindows()) return; // links need an elevated user there
        Connector("card1-DVI-I-1", "connected", "enabled");
        var device = Directory.CreateDirectory(Path.Combine(_root, "class", "drm", "card1", "device")).FullName;
        Directory.CreateSymbolicLink(Path.Combine(device, "driver"), "../../../bus/platform/drivers/evdi");

        Assert.Equal(MonitorOutput.Indirect, LinuxDisplayReader.ReadMonitors(_root)!.Single().Output);
    }

    [Fact]
    public void TheFirmwarePictureAloneMeansUnknown()
    {
        Connector("card0-Unknown-1", "connected", "enabled");

        Assert.Null(LinuxDisplayReader.ReadMonitors(_root));
    }

    [Fact]
    public void NoConnectorsMeansUnknownNotNone() => Assert.Null(LinuxDisplayReader.ReadMonitors(_root));
}
