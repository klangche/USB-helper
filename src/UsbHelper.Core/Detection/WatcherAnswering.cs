namespace UsbHelper.Core.Detection;

/// <summary>
/// Whether a USB watcher answers (#472): it does from the start, stops while reads of the USB tree fail, and answers
/// again on the next good read. Only a change is passed on, so the log gets one line for each.
/// </summary>
public sealed class WatcherAnswering(Action<bool>? onChange)
{
    private bool answering = true;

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
