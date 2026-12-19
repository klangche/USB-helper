using UsbHelper.App.ViewModels;
using UsbHelper.Core.Detection;

namespace UsbHelper.App.Tests;

public class ReportProofTests
{
    [Fact]
    public void TheProofNamesEachControllersTierLimitAndSaysWhenItIsNotReported()
    {
        var hub = new UsbNode("hub", UsbNodeKind.Hub, "Hub", []);
        UsbNode[] tree =
        [
            new("c1", UsbNodeKind.Controller, "Controller A", [hub]) { TierLimit = 6 },
            new("c2", UsbNodeKind.Controller, "Controller B", []),
        ];

        var text = ReportProof.Text(tree, "macOS 26.2.0", "0.17.0", "Database v6");

        Assert.Contains("Controllers: 2.", text, StringComparison.Ordinal);
        Assert.Contains("Controller A: tier limit 6, so 1 hub(s) inside the computer; 1 hub(s) listed", text, StringComparison.Ordinal);
        Assert.Contains("Controller B: tier limit not reported; 0 hub(s) listed", text, StringComparison.Ordinal);
    }
}
