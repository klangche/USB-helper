using System.Text;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.Detection;
using UsbHelper.Core.Export;

namespace UsbHelper.App.Tests;

// Owner 2026-12-22: a report JSON opens for viewing; the connected devices are ignored until it is closed.
public class ViewFileTests
{
    private static readonly DateTime Created = new(2026, 12, 22, 9, 0, 0);

    private static UsbNode Controller(string id, params UsbNode[] children) => new(id, UsbNodeKind.Controller, id, children);

    private static MainViewModel NewViewModel(ComputerIdentity identity) =>
        new(DatabaseFolder.Load("Dell Inc.", "Latitude 7450", status: "verified"), [], identity, () => null);

    private static string Json(MainViewModel viewModel)
    {
        using var buffer = new MemoryStream();
        viewModel.WriteReportJson(buffer, "export", "", "", Created, diagnostics: "{\"schema_version\":1,\"sections\":{}}");
        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    [Fact]
    public void AFileReplacesTheLiveTreeAndCloseBringsItBack()
    {
        var other = NewViewModel(new ComputerIdentity("Other Inc.", "Model X", Platform: "os-p"));
        other.Load([Controller("FILE")]);
        var json = Json(other);
        var live = NewViewModel(new ComputerIdentity("Dell Inc.", "Latitude 7450", Platform: "os-p"));
        live.Load([Controller("LIVE")]);

        Assert.Null(live.OpenFile("other.json", json));

        Assert.True(live.IsViewing);
        Assert.Contains("Model X", live.ViewingText);
        Assert.Contains("Model X", live.DetectedComputer);
        Assert.False(live.RefreshCommand.CanExecute(null));
        Assert.True(live.CloseFileCommand.CanExecute(null));
        Assert.Equal("✕ Close file", live.RefreshOrCloseLabel);

        // What is plugged in meanwhile is kept, not shown.
        live.Load([Controller("LIVE2")]);
        Assert.True(live.IsViewing);

        live.CloseFile();

        Assert.False(live.IsViewing);
        Assert.Contains("Latitude 7450", live.DetectedComputer);
        Assert.Equal(OperatingSystem.IsMacOS() ? "Refresh ⌘R" : "Refresh Ctrl+R", live.RefreshOrCloseLabel);
    }

    [Fact]
    public void RefreshIsOfferedAgainWhenTheReadEnds()
    {
        var viewModel = NewViewModel(new ComputerIdentity("Dell Inc.", "Latitude 7450", Platform: "os-p"));
        var offered = false;
        viewModel.IsLoading = true;
        viewModel.RefreshOrCloseCommand.CanExecuteChanged += (_, _) => offered = viewModel.RefreshOrCloseCommand.CanExecute(null);

        viewModel.IsLoading = false;

        Assert.True(offered);
    }

    [Fact]
    public void TheJsonOfAViewedFileKeepsItsRawData()
    {
        var other = NewViewModel(new ComputerIdentity("Other Inc.", "Model X", Platform: "os-p"));
        other.Load([Controller("FILE")]);
        var live = NewViewModel(new ComputerIdentity("Dell Inc.", "Latitude 7450", Platform: "os-p"));
        live.Load([Controller("LIVE")]);
        live.OpenFile("other.json", Json(other));

        var saved = Json(live);

        Assert.Contains("Model X", saved);
        Assert.DoesNotContain("Latitude", saved);
        Assert.Contains("schema_version", saved);
    }

    [Fact]
    public void ABrokenFileChangesNothing()
    {
        var live = NewViewModel(new ComputerIdentity("Dell Inc.", "Latitude 7450", Platform: "os-p"));
        live.Load([Controller("LIVE")]);

        var error = live.OpenFile("bad.json", "{ not json");

        Assert.NotNull(error);
        Assert.False(live.IsViewing);
    }
}
