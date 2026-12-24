using System.ComponentModel;
using System.Runtime.Versioning;
using UsbHelper.Core.Detection;
using UsbHelper.Core.Throughput;
using UsbHelper.Detection.Linux;
using UsbHelper.Detection.MacOS;
using UsbHelper.Detection.Windows;

namespace UsbHelper.App.Platform;

/// <summary>
/// The operating system's detection behind the Core contracts (#160): USB detector, computer identity and displays.
/// <see cref="Current"/> is the only place that picks them; the rest of the app uses only this.
/// </summary>
/// <param name="Name">The operating system, as shown in the log.</param>
/// <param name="IsSupported">False when detection for this operating system does not exist yet.</param>
/// <param name="ReadMonitors">The displays, or null (unknown) when the operating system cannot report them.</param>
/// <param name="Throughput">The drive and network adapter counters for the Speed test (#587), or null when none.</param>
public sealed record PlatformServices(
    string Name,
    bool IsSupported,
    IUsbDetector Detector,
    Func<ComputerIdentity> ReadIdentity,
    Func<IReadOnlyList<DisplayMonitor>?> ReadMonitors,
    IThroughputReader? Throughput = null)
{
    public static PlatformServices Current() =>
        OperatingSystem.IsWindows() ? Windows() : OperatingSystem.IsMacOS() ? MacOS() : OperatingSystem.IsLinux() ? Linux() : Unsupported();

    [SupportedOSPlatform("windows")]
    public static PlatformServices Windows() => new(
        "Windows", IsSupported: true, new WindowsUsbDetector(), WindowsComputerIdentity.Read, ReadWindowsMonitors,
        new WindowsThroughputReader());

    [SupportedOSPlatform("macos")]
    public static PlatformServices MacOS() => new(
        "macOS", IsSupported: true, new MacUsbDetector(), MacComputerIdentity.Read, ReadMacMonitors,
        new MacThroughputReader());

    // Not shipped yet (#1096): the tree only. Identity and displays stay unknown until their steps are built.
    [SupportedOSPlatform("linux")]
    public static PlatformServices Linux() => new(
        "Linux", IsSupported: true, new LinuxUsbDetector(), () => new ComputerIdentity(null, null, MachineName: Environment.MachineName), () => null);

    /// <summary>
    /// For any operating system without detection: it reports that detection is not available and never returns
    /// made-up data.
    /// </summary>
    public static PlatformServices Unsupported() => new(
        OperatingSystem.IsMacOS() ? "macOS" : "this operating system", IsSupported: false,
        new UnsupportedUsbDetector(), () => new ComputerIdentity(null, null, MachineName: Environment.MachineName), () => null);

    // Unknown rather than a guess when Windows cannot report the display configuration.
    [SupportedOSPlatform("windows")]
    private static IReadOnlyList<DisplayMonitor>? ReadWindowsMonitors()
    {
        try
        {
            return WindowsDisplayReader.ReadMonitors();
        }
        catch (Win32Exception)
        {
            return null;
        }
    }

    // Unknown rather than a guess when System Information cannot report the displays.
    [SupportedOSPlatform("macos")]
    private static IReadOnlyList<DisplayMonitor>? ReadMacMonitors()
    {
        try
        {
            return new MacDisplayReader().ReadMonitors();
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }
}
