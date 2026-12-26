using UsbHelper.Core.Detection;
using UsbHelper.Core.Diagnostics;
using static UsbHelper.Core.Tests.Detection.TestTree;

namespace UsbHelper.Core.Tests.Diagnostics;

public class SessionHistoryTests
{
    private static readonly IReadOnlyList<UsbNode> WithHub = [Controller("C1", Hub("ROOT", Hub("HUB", Device("KEYBOARD")), Device("MOUSE")))];
    private static readonly IReadOnlyList<UsbNode> HubUnplugged = [Controller("C1", Hub("ROOT", null, Device("MOUSE")))];

    [Fact]
    public void NothingIsMissingWhileEverythingIsConnected()
    {
        var history = new SessionHistory();
        history.Record(WithHub);

        Assert.Empty(history.Missing(WithHub));
    }

    [Fact]
    public void UnpluggedHubAndWhatWasBehindItAreMissing()
    {
        var history = new SessionHistory();
        history.Record(WithHub);

        var missing = history.Missing(HubUnplugged);

        Assert.Equal(["HUB", "KEYBOARD"], missing.Select(device => device.Node.Id).Order());
        Assert.Equal("Port 1 of HUB", missing.Single(device => device.Node.Id == "KEYBOARD").PortName);
    }

    [Fact]
    public void DeviceThatReturnsIsNoLongerMissing()
    {
        var history = new SessionHistory();
        history.Record(WithHub);
        history.Record(HubUnplugged);

        Assert.Empty(history.Missing(WithHub));
    }

    [Fact]
    public void DeviceThatReturnsIsReconnectedWithWhatWasBehindIt()
    {
        var history = new SessionHistory();
        history.Record(WithHub);
        history.Record(HubUnplugged);
        history.Record(WithHub);

        Assert.Equal(["HUB", "KEYBOARD"], history.Reconnected(WithHub).Select(device => device.Node.Id).Order());
        Assert.Equal("Port 1 of HUB", history.Reconnected(WithHub).Single(device => device.Node.Id == "KEYBOARD").PortName);
    }

    // #543: a reconnect is shown with its time.
    [Fact]
    public void AReconnectKeepsWhenItCameBack()
    {
        var clock = new Clock();
        var history = new SessionHistory(clock);
        history.Record(WithHub);
        history.Record(HubUnplugged);
        clock.Now = clock.Now.AddMinutes(3);
        history.Record(WithHub);

        Assert.All(history.Reconnected(WithHub), device => Assert.Equal(clock.Now, device.At));
        Assert.All(history.Missing(HubUnplugged), device => Assert.Null(device.At));
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 6, 9, 30, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    [Fact]
    public void DropTheDetectionReportsAsReconnectIsReconnected()
    {
        var history = new SessionHistory();
        history.Record(WithHub);

        history.Reconnect("KEYBOARD");

        Assert.Equal(["KEYBOARD"], history.Reconnected(WithHub).Select(device => device.Node.Id));
        Assert.Empty(history.Missing(WithHub));
    }

    [Fact]
    public void DeviceThatNeverLeftOrIsStillGoneIsNotReconnected()
    {
        var history = new SessionHistory();
        history.Record(WithHub);
        history.Record(HubUnplugged);

        Assert.Empty(history.Reconnected(HubUnplugged));
        Assert.Empty(history.Reconnected(WithHub)); // Not recorded as back yet.
    }

    [Fact]
    public void ReconnectedDeviceThatLeavesAgainIsMissingNotReconnected()
    {
        var history = new SessionHistory();
        history.Record(WithHub);
        history.Record(HubUnplugged);
        history.Record(WithHub);
        history.Record(HubUnplugged);

        Assert.Empty(history.Reconnected(HubUnplugged));
        Assert.Equal(["HUB", "KEYBOARD"], history.Missing(HubUnplugged).Select(device => device.Node.Id).Order());
    }

    [Fact]
    public void DeviceBehindAHubThatCouldNotBeReadForAWhileIsNotReconnected()
    {
        var unreadable = new UsbNode("HUB", UsbNodeKind.Hub, "HUB", []) { Problem = "Could not read the hub: The device is not ready." };
        IReadOnlyList<UsbNode> hubUnreadable = [Controller("C1", Hub("ROOT", unreadable, Device("MOUSE")))];
        var history = new SessionHistory();
        history.Record(WithHub);
        history.Record(hubUnreadable);
        history.Record(WithHub);

        Assert.Empty(history.Reconnected(WithHub));
    }

    [Fact]
    public void ClearedReconnectedDeviceIsNoLongerReported()
    {
        var history = new SessionHistory();
        history.Record(WithHub);
        history.Record(HubUnplugged);
        history.Record(WithHub);

        history.Clear("KEYBOARD");

        Assert.Equal(["HUB"], history.Reconnected(WithHub).Select(device => device.Node.Id));
    }

    [Fact]
    public void ClearedDeviceIsNoLongerReported()
    {
        var history = new SessionHistory();
        history.Record(WithHub);

        history.Clear("KEYBOARD");

        Assert.Equal(["HUB"], history.Missing(HubUnplugged).Select(device => device.Node.Id));
    }

    [Fact]
    public void PlaceholderForUnidentifiedDeviceIsNotRemembered()
    {
        IReadOnlyList<UsbNode> failed = [Controller("C1", Hub("ROOT", Device("ROOT|port1|device", "The device failed enumeration.")))];
        IReadOnlyList<UsbNode> identified = [Controller("C1", Hub("ROOT", Device("MOUSE")))];
        var history = new SessionHistory();
        history.Record(failed);

        Assert.Empty(history.Missing(identified));
    }

    [Fact]
    public void MissingDeviceKnowsWhatItWasBehind()
    {
        var history = new SessionHistory();
        history.Record(WithHub);

        var keyboard = history.Missing(HubUnplugged).Single(device => device.Node.Id == "KEYBOARD");

        Assert.Equal(["C1", "ROOT", "ROOT|port1", "HUB", "HUB|port1"], keyboard.AncestorIds);
    }

    [Fact]
    public void DeviceMovedToAnotherPortRemembersItsNewPort()
    {
        IReadOnlyList<UsbNode> moved = [Controller("C1", Hub("ROOT", Hub("HUB", Device("KEYBOARD")), null, Device("MOUSE")))];
        IReadOnlyList<UsbNode> gone = [Controller("C1", Hub("ROOT", Hub("HUB", Device("KEYBOARD")), null, null))];
        var history = new SessionHistory();
        history.Record(WithHub);
        history.Record(moved);

        Assert.Equal("ROOT|port3", Assert.Single(history.Missing(gone)).PortId);
    }

    private static IReadOnlyList<UsbNode> UserPorts(UsbNode? hub) =>
        [Controller("C1", Hub("ROOT", hub, Device("MOUSE")).Connectable(true, true))];

    // Linus's Mac, 2026-12-26: everything on a port unplugged is no dropout, in whatever order it goes.
    [Fact]
    public void WhatWasOnAPortThatIsNowEmptyIsNotListed()
    {
        var history = new SessionHistory();
        history.Record(UserPorts(Hub("HUB", Device("KEYBOARD"))));
        history.Record(UserPorts(Hub("HUB", (UsbNode?)null)));

        Assert.Empty(history.Dropped(UserPorts(null)));
        Assert.Equal(2, history.Missing(UserPorts(null)).Count); // Still remembered, so it comes back as "reconnected".
    }

    [Fact]
    public void WhatDropsWhileItsPortStaysInUseIsListed()
    {
        var history = new SessionHistory();
        history.Record(UserPorts(Hub("HUB", Device("KEYBOARD"))));
        var noKeyboard = UserPorts(Hub("HUB", (UsbNode?)null));

        Assert.Equal(["KEYBOARD"], history.Dropped(noKeyboard).Select(device => device.Node.Id));
    }

    // #206: "Refresh and clear log" forgets disconnected and reconnected devices.
    [Fact]
    public void ResetForgetsMissingAndReconnectedDevices()
    {
        var history = new SessionHistory();
        history.Record(WithHub);
        history.Record(HubUnplugged);
        history.Record(WithHub);
        history.Record(HubUnplugged);

        history.Reset();
        history.Record(HubUnplugged);

        Assert.Empty(history.Missing(HubUnplugged));
        Assert.Empty(history.Reconnected(HubUnplugged));
    }
}
