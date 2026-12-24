using UsbHelper.Core.Detection;

namespace UsbHelper.Detection.Linux;

/// <summary>Reads the tree again after each interval and passes on what differs from the last read.</summary>
internal sealed class LinuxUsbWatcher : IDisposable
{
    private readonly Func<IReadOnlyList<UsbNode>> _read;
    private readonly Action<IReadOnlyList<UsbChange>> _onChanges;
    private readonly TimeSpan _interval;
    private readonly WatcherAnswering _answering;
    private readonly object _gate = new();
    private readonly Timer _timer;
    private IReadOnlyList<UsbNode> _tree;
    private bool _disposed;

    public LinuxUsbWatcher(Func<IReadOnlyList<UsbNode>> read, IReadOnlyList<UsbNode> tree, Action<IReadOnlyList<UsbChange>> onChanges,
        TimeSpan interval, Action<bool>? onAnswering)
    {
        _read = read;
        _tree = tree;
        _onChanges = onChanges;
        _interval = interval;
        _answering = new WatcherAnswering(onAnswering);
        _timer = new Timer(_ => Poll());
        _timer.Change(interval, Timeout.InfiniteTimeSpan);
    }

    // One shot, set again when done, so two polls never run at once. Dispose waits for a running callback on _gate.
    private void Poll()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }
            try
            {
                var current = _read();
                _answering.Report(true);
                var changes = UsbTreeDiff.Compare(_tree, current);
                _tree = current;
                if (changes.Count > 0)
                {
                    _onChanges(changes);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                _answering.Report(false);
            }
            _timer.Change(_interval, Timeout.InfiniteTimeSpan);
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            _timer.Dispose();
        }
    }
}
