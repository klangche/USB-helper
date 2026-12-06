using System.Runtime.Versioning;
using UsbHelper.Core.Detection;

namespace UsbHelper.Detection.Windows;

/// <summary>USB detection on Windows.</summary>
[SupportedOSPlatform("windows")]
public sealed class WindowsUsbDetector : IUsbDetector
{
    public IReadOnlyList<UsbNode> Enumerate() => UsbTreeBuilder.Build(WindowsUsbReader.Read());

    public IDisposable Watch(IReadOnlyList<UsbNode> tree, Action<IReadOnlyList<UsbChange>> onChanges, Action<bool>? onAnswering = null) =>
        new WindowsUsbWatcher(tree, onChanges, onAnswering);
}
