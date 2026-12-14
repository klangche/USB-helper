using UsbHelper.App.ViewModels;
using UsbHelper.Core.Database;
using UsbHelper.Core.Detection;
using UsbHelper.Core.Export;

namespace UsbHelper.App.Tests;

/// <summary>
/// #523: the same room on a Windows PC and on a Mac is rated the same for every system under every philosophy. The
/// fixture is the owner's HP EliteBook setup; the Mac is the same room with the Mac's identity, until the owner's own
/// Mac and ASUS B540 exports (same room, USB4 port) are added to this folder.
/// </summary>
public class SetupComparisonTests
{
    private static SetupFile Pc() => SetupFile.FromJson(File.ReadAllText(
        Path.Combine(AppContext.BaseDirectory, "Setup", "hp-elitebook-840-g8-usb4-dock", "setup.json")));

    private static SetupFile MacOf(SetupFile room) => room with
    {
        Computer = new ComputerIdentity("Apple Inc.", "Mac15,6", "Apple M3 Pro", "macos-apple-silicon"),
    } with
    { HostOs = "macOS 27.2.0" };

    private static HardwareDatabase Database()
    {
        var files = EmbeddedDatabase.Files();
        var format = files.Keys.Max();
        return DatabaseFormats.Read(format, files[format]);
    }

    [Fact]
    public void TheSameRoomOnAPcAndOnAMacIsRatedTheSameEverywhere()
    {
        var pc = Pc();
        Assert.Empty(SetupComparison.Differences(Database(), pc, "PC", MacOf(pc), "Mac"));
    }

    [Fact]
    public void ADifferentRoomIsNamedPerPhilosophyAndSystem()
    {
        var pc = Pc();
        var mac = MacOf(pc);
        // The Mac's recording lacks the room's hubs: the ratings of some philosophy and system change.
        mac = mac with { Controllers = [] };

        var differences = SetupComparison.Differences(Database(), pc, "PC", mac, "Mac");

        Assert.NotEmpty(differences);
        Assert.All(differences, line => Assert.Contains(" · ", line, StringComparison.Ordinal));
    }

    [Fact]
    public void ADifferentUsb4LinkIsNamed()
    {
        var pc = Pc();
        var dock = pc with { Controllers = [.. pc.Controllers.Select(controller => controller with { Usb4Routers = 1, Usb4Rate = new Usb4LinkRate(20, 2, false) })] };
        var slower = dock with { Controllers = [.. dock.Controllers.Select(controller => controller with { Usb4Rate = new Usb4LinkRate(10, 1, false) })] };

        Assert.DoesNotContain(SetupComparison.Differences(Database(), dock, "PC", MacOf(dock), "Mac"), each => each.StartsWith("USB4 link", StringComparison.Ordinal));
        var line = Assert.Single(SetupComparison.Differences(Database(), dock, "PC", slower, "Mac"), each => each.StartsWith("USB4 link", StringComparison.Ordinal));
        Assert.Contains("40 Gbps (2 × 20)", line, StringComparison.Ordinal);
        Assert.Contains("10 Gbps (1 × 10)", line, StringComparison.Ordinal);
    }

    [Fact]
    public void TheHostSystemIsInTheSetupFile()
    {
        var read = SetupFile.FromJson(MacOf(Pc()).ToJson());
        Assert.Equal("macOS 27.2.0", read.HostOs);
    }
}
