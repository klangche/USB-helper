using UsbHelper.Core.Detection;

namespace UsbHelper.Core.Tests.Detection;

/// <summary>Whether a USB watcher answers (#472): reported only when it changes.</summary>
public class WatcherAnsweringTests
{
    [Fact]
    public void OnlyChangesAreReportedStartingFromAnswering()
    {
        var reported = new List<bool>();
        var answering = new WatcherAnswering(reported.Add);

        answering.Report(true);
        answering.Report(false);
        answering.Report(false);
        answering.Report(true);

        Assert.Equal([false, true], reported);
    }

    [Fact]
    public void WithoutACallbackNothingHappens() => new WatcherAnswering(null).Report(false);

    [Fact]
    public void AReadThatThrowsIsReturnedAndReportedInsteadOfEscaping()
    {
        var reported = new List<bool>();
        var answering = new WatcherAnswering(reported.Add);
        var error = new InvalidOperationException("device gone");

        Assert.Same(error, answering.Try(() => throw error));
        Assert.Same(error, WatcherAnswering.LastError);
        Assert.Null(answering.Try(() => { }));

        Assert.Equal([false, true], reported);
    }
}
