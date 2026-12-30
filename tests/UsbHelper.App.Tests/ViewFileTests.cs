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
        // The file's computer is named only while "This computer" is on.
        Assert.DoesNotContain("Model X", live.ViewingText);
        live.IncludeThisComputer = true;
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
    public void WithoutThisComputerAViewedFilesReportNamesNoComputer()
    {
        var other = NewViewModel(new ComputerIdentity("Other Inc.", "Model X", Platform: "os-p"));
        other.Load([Controller("FILE")]);
        var live = NewViewModel(new ComputerIdentity("Dell Inc.", "Latitude 7450", Platform: "os-p"));
        live.Load([Controller("LIVE")]);
        live.OpenFile("other.json", Json(other));
        live.IncludeThisComputer = false;

        Assert.DoesNotContain("Model X", TreeText.Render(live.Roots[0]), StringComparison.Ordinal);
        Assert.DoesNotContain("Model X", live.Report(DateTime.Now, null, null, "0").Tree[0].Text, StringComparison.Ordinal);
    }

    // Clear then Close file crashed, and Clear wiped this computer's own log.
    [Fact]
    public void AnOpenedFilesLogCannotBeCleared()
    {
        var other = NewViewModel(new ComputerIdentity("Other Inc.", "Model X", Platform: "os-p"));
        other.Load([Controller("FILE")]);
        var live = NewViewModel(new ComputerIdentity("Dell Inc.", "Latitude 7450", Platform: "os-p"));
        live.Load([Controller("LIVE")]);
        live.OpenFile("other.json", Json(other));
        var shown = live.Log.Lines.Count;

        live.Log.Clear();

        Assert.False(live.Log.CanClear);
        Assert.Equal(shown, live.Log.Lines.Count);
        live.CloseFile();
        Assert.True(live.Log.CanClear);
        Assert.Contains(live.Log.Lines, line => line.Contains("Closed the file", StringComparison.Ordinal));
    }

    [Fact]
    public void TheJsonNamesNoOneInAPhonesName()
    {
        var viewModel = NewViewModel(new ComputerIdentity("Dell Inc.", "Latitude 7450", Platform: "os-p"));
        viewModel.Load([Controller("LIVE")]);
        viewModel.Note("Camera Anna – iPhone-kamera opened");
        using var buffer = new MemoryStream();
        viewModel.ReportFileKey = null;

        viewModel.WriteReportJson(buffer, "export", "", "", Created, diagnostics: "{\"name\":\"Anna’s iPhone\"}");

        Assert.DoesNotContain("Anna", Encoding.UTF8.GetString(buffer.ToArray()), StringComparison.Ordinal);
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

    // Owner 2026-12-22: while a file is open, plugging and unplugging change nothing (tree, log, status, the live line). The
    // Windows and macOS watchers both end in MainViewModel.Apply, so this is the one path for both.
    [Fact]
    public void PluggingAndUnpluggingChangeNothingWhileAFileIsOpen()
    {
        var other = NewViewModel(new ComputerIdentity("Other Inc.", "Model X", Platform: "os-p"));
        other.Load([Controller("FILE")]);
        var log = new UsbHelper.Core.Diagnostics.EventLog();
        var live = new MainViewModel(DatabaseFolder.Load("Dell Inc.", "Latitude 7450", status: "verified"), [],
            new ComputerIdentity("Dell Inc.", "Latitude 7450", Platform: "os-p"), () => null, log);
        var device = new UsbNode("DEV", UsbNodeKind.Device, "Mouse", []);
        live.Load([Controller("LIVE")]);
        live.OpenFile("other.json", Json(other));
        var treeBefore = TreeText.Render(live.Roots[0]);
        var logBefore = log.Entries.Count;
        var marksBefore = live.Aliveness.Trace.Marks.Count;

        live.Apply([new UsbChange(UsbChangeKind.Added, "LIVE", device)]);
        live.Apply([new UsbChange(UsbChangeKind.Removed, "LIVE", device)]);
        live.Apply([new UsbChange(UsbChangeKind.Reconnected, "LIVE", device)]);

        Assert.Equal(treeBefore, TreeText.Render(live.Roots[0]));
        Assert.Equal(logBefore, log.Entries.Count);
        Assert.Equal(marksBefore, live.Aliveness.Trace.Marks.Count);
        Assert.Equal("Simulating opened file", live.Aliveness.StatusText);
    }

    [Fact]
    public void ClosingTheFileStartsWatchingAgainFromWhatIsPluggedInNow()
    {
        var other = NewViewModel(new ComputerIdentity("Other Inc.", "Model X", Platform: "os-p"));
        other.Load([Controller("FILE")]);
        var live = NewViewModel(new ComputerIdentity("Dell Inc.", "Latitude 7450", Platform: "os-p"));
        live.Load([Controller("LIVE")]);
        var reads = 0;
        live.RefreshRequested += () => reads++;
        live.OpenFile("other.json", Json(other));

        live.CloseFile();

        Assert.Equal(1, reads);
        Assert.Equal("Watching", live.Aliveness.StatusText);
    }

    // Owner 2026-12-22: an opened file shows 100% what was plugged in on the other computer, and nothing from this one.
    [Fact]
    public void AnOpenedFileShowsNothingFromThisComputer()
    {
        var other = NewViewModel(new ComputerIdentity("Other Inc.", "Model X", Platform: "os-p"));
        other.Load([Controller("FILE")]);
        var node = System.Text.Json.Nodes.JsonNode.Parse(Json(other))!;
        node["computer"]!["os"] = "Windows 99.0.0";
        node["setup"]!["host_os"] = "Windows 99.0.0";
        var log = new UsbHelper.Core.Diagnostics.EventLog();
        var live = new MainViewModel(DatabaseFolder.Load("Dell Inc.", "Latitude 7450", status: "verified"), [],
            new ComputerIdentity("Dell Inc.", "Latitude 7450", Platform: "os-p"), () => null, log);
        live.Load([Controller("LIVE")]);
        log.Add("LOCAL-ONLY-LINE");
        live.OpenFile("other.json", node.ToJsonString());

        var saved = Json(live);

        // The system, the log and the tests are the file's; nothing of this computer's is in what is saved or shown.
        Assert.Contains("Windows 99.0.0", saved);
        Assert.DoesNotContain(System.Runtime.InteropServices.RuntimeInformation.OSDescription, saved);
        Assert.DoesNotContain("LOCAL-ONLY-LINE", saved);
        Assert.DoesNotContain("LOCAL-ONLY-LINE", live.Log.Export());
        Assert.DoesNotContain(live.Log.Lines, line => line.Contains("LOCAL-ONLY-LINE", StringComparison.Ordinal));
        Assert.DoesNotContain("LIVE", saved.Replace("LIVE-", "", StringComparison.Ordinal).Split("\"tree\"")[1].Split("\"log\"")[0]);

        live.CloseFile();

        // Back: this computer's log again, without a line the file's judging wrote.
        Assert.Contains("LOCAL-ONLY-LINE", live.Log.Export());
        Assert.DoesNotContain("FILE", live.Log.Export());
        Assert.Contains(live.Log.Lines, line => line.Contains("LOCAL-ONLY-LINE", StringComparison.Ordinal));
    }
}
