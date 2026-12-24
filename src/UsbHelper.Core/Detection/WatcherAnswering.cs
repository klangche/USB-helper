namespace UsbHelper.Core.Detection;

/// <summary>
/// Whether a USB watcher answers (#472): it does from the start, stops while reads of the USB tree fail, and answers
/// again on the next good read. Only a change is passed on, so the log gets one line for each.
/// </summary>
public sealed class WatcherAnswering(Action<bool>? onChange)
{
    private bool answering = true;

    /// <summary>The newest failed read, for the log line that says changes cannot be read.</summary>
    public static Exception? LastError { get; private set; }

    /// <summary>
    /// Runs one read on a watcher's timer thread, where an escaping exception ends the app. Returns what it threw, or null,
    /// and reports either.
    /// </summary>
    public Exception? Try(Action read)
    {
        try
        {
            read();
        }
        catch (Exception e)
        {
            LastError = e;
            Report(false);
            return e;
        }
        Report(true);
        return null;
    }

    /// <summary>Call after each read: true when it succeeded.</summary>
    public void Report(bool answers)
    {
        if (answers != answering)
        {
            answering = answers;
            onChange?.Invoke(answers);
        }
    }
}
