using System.Collections.Concurrent;
using UsbHelper.Core.Detection;

namespace UsbHelper.Detection.Linux;

/// <summary>USB detection on Linux, read from sysfs. Needs no root.</summary>
public sealed class LinuxUsbDetector : IUsbDetector
{
    // sysfs sends no file change events, so the tree is read again on a timer. Reading it asks the devices nothing:
    // the kernel answers from what it read when they were plugged in.
    internal static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(500);

    private readonly string _sys;

    public LinuxUsbDetector() : this("/sys")
    {
    }

    internal LinuxUsbDetector(string sys) => _sys = sys;

    // What each port's over-current count was, so only an event during this run is shown.
    private readonly ConcurrentDictionary<string, UsbTreeBuilder.PortCount> _overcurrents = new();

    public IReadOnlyList<UsbNode> Enumerate() => UsbTreeBuilder.Build(_sys, overcurrents: _overcurrents);

    public IDisposable Watch(IReadOnlyList<UsbNode> tree, Action<IReadOnlyList<UsbChange>> onChanges, Action<bool>? onAnswering = null) =>
        new LinuxUsbWatcher(Enumerate, tree, onChanges, PollInterval, onAnswering);
}
