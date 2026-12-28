using UsbHelper.App.ViewModels;
using UsbHelper.Core.Database;
using UsbHelper.Core.Detection;
using UsbHelper.Core.Diagnostics;

namespace UsbHelper.App.Tests;

/// <summary>
/// Owner 2026-12-26: the same tiers give the same outcome, whatever added the "+1": a ticked system, this computer
/// measured, or both. A measured computer beside a milder ticked system read "Over limit" on a green row.
/// </summary>
public class SameVerdictTests
{
    private static UsbNode Port(UsbNode child) =>
        new($"{child.Id}|port", UsbNodeKind.Port, "Port 1", [child]) { PortNumber = 1, Bus = UsbBus.Usb3, UserConnectable = true };

    private static UsbNode Hub(string id, UsbNode child) => new(id, UsbNodeKind.Hub, id, [Port(child)]);

    // A camera at tier 4 on an M-series Mac, which adds one: 5, over USB-Helper's camera limit of 4.
    private static readonly IReadOnlyList<UsbNode> Desk =
    [
        new("C1", UsbNodeKind.Controller, "C1",
            [Hub("ROOT", Hub("HUB1", Hub("HUB2", new UsbNode("CAM", UsbNodeKind.Device, "Camera", []) { DeviceKind = UsbDeviceKind.Camera })))])
        { TierLimit = 6 },
    ];

    [Theory]
    [InlineData(false, "macos-apple-silicon")] // Not measured, M-series ticked.
    [InlineData(true, "macos-apple-silicon")] // Measured, M-series ticked.
    [InlineData(true, "")] // Measured alone.
    [InlineData(true, "windows-intel")] // Measured, beside a system that adds nothing: never milder.
    public void TheSameTiersGiveTheSameOutcome(bool measured, string ticked)
    {
        var files = EmbeddedDatabase.Files();
        var database = DatabaseFormats.Read(files.Keys.Max(), files[files.Keys.Max()]);
        var window = new MainViewModel(database, [], new ComputerIdentity("Apple Inc.", "MacBookPro18,2", "Apple M1 Max", "macos-apple-silicon"), () => []);
        window.IncludeThisComputer = measured;
        foreach (var option in window.OperatingSystems)
        {
            option.IsChecked = option.Profile.Id == ticked;
        }
        window.Load(Desk);

        var camera = Flat(window.Roots[0]).Single(row => row.Id == "CAM");
        Assert.Equal((4, 5), (camera.Tier, camera.BarWithComputer));
        Assert.Equal(ConnectionStatus.Orange, camera.Status);
        Assert.NotNull(camera.LimitWarning);
        Assert.Equal(StatusColors.Hex(ConnectionStatus.Orange), window.OverallColor);
        Assert.Contains(window.Findings, finding => finding.Header.Contains("Camera", StringComparison.Ordinal));
    }

    // Not measured, this computer has no say: only the ticked system judges, here one that adds nothing.
    [Theory]
    [InlineData("windows-intel")]
    [InlineData("")]
    public void NotMeasuredThisComputerIsNotInTheVerdict(string ticked)
    {
        var files = EmbeddedDatabase.Files();
        var database = DatabaseFormats.Read(files.Keys.Max(), files[files.Keys.Max()]);
        var window = new MainViewModel(database, [], new ComputerIdentity("Apple Inc.", "MacBookPro18,2", "Apple M1 Max", "macos-apple-silicon"), () => []);
        foreach (var option in window.OperatingSystems)
        {
            option.IsChecked = option.Profile.Id == ticked;
        }
        window.Load(Desk);

        var camera = Flat(window.Roots[0]).Single(row => row.Id == "CAM");
        Assert.Null(window.ThisComputerRow);
        Assert.Null(camera.BarWithComputer);
        Assert.Null(camera.LimitWarning);
        Assert.NotEqual(ConnectionStatus.Orange, camera.Status);
    }

    // A simulated laptop's built-in hubs colour the row, so they give it the tag too, on this Mac or any other computer.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ASimulatedLaptopTagsWhatItColours(bool measured)
    {
        var files = EmbeddedDatabase.Files();
        var database = DatabaseFormats.Read(files.Keys.Max(), files[files.Keys.Max()]);
        var window = new MainViewModel(database, [], new ComputerIdentity("Apple Inc.", "MacBookPro18,2", "Apple M1 Max", "macos-apple-silicon"), () => []);
        window.IncludeThisComputer = measured;
        window.Computers.First(option => option.Laptop is { BuiltInHubs: 1 } && option.Profile.Platform == "macos").IsChecked = true;
        window.Load(Desk);

        var camera = Flat(window.Roots[0]).Single(row => row.Id == "CAM");
        Assert.Equal(ConnectionStatus.Orange, camera.Status);
        Assert.NotNull(camera.LimitWarning);
    }

    private static IEnumerable<NodeViewModel> Flat(NodeViewModel item) => item.Children.SelectMany(Flat).Prepend(item);
}
