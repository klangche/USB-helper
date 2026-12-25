using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;

namespace UsbHelper.Detection.MacOS;

/// <summary>
/// Audio devices' configuration descriptors, read in a second process: the read goes through IOUSBLib's function tables,
/// where a fault kills the process. The app starts itself with <see cref="Argument"/> and the device's registry entry
/// id; if that run fails in any way, the device has no descriptor and shows the neutral sound icon.
/// </summary>
public static class MacAudioDescriptors
{
    public const string Argument = "--usb-audio-descriptor";

    private const int TimeoutMilliseconds = 3000;

    // An entry id is never used again before a restart, so each attached device is asked once, also after a failure.
    private static readonly ConcurrentDictionary<ulong, byte[]?> Known = new();

    /// <summary>The app's own executable, set by the app; null (tests, "dotnet x.dll") reads nothing.</summary>
    public static string? HelperPath { get; set; }

    /// <summary>The second process: prints the descriptor of the entry in <paramref name="id"/> as Base64.</summary>
    [SupportedOSPlatform("macos")]
    public static int RunHelper(string id)
    {
        if (!ulong.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var entryId)
            || IoKit.ConfigurationDescriptorOf(entryId) is not { } descriptor)
        {
            return 1;
        }

        Console.Out.Write(Convert.ToBase64String(descriptor));
        return 0;
    }

    internal static byte[]? For(ulong entryId) =>
        HelperPath is { } path ? Known.GetOrAdd(entryId, id => Run(path, [Argument, id.ToString(CultureInfo.InvariantCulture)])) : null;

    /// <summary>What the program printed, decoded; null when it failed, crashed, hung or printed something else.</summary>
    internal static byte[]? Run(string path, IReadOnlyList<string> arguments)
    {
        try
        {
            var start = new ProcessStartInfo(path) { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
            foreach (var argument in arguments)
            {
                start.ArgumentList.Add(argument);
            }

            using var process = Process.Start(start);
            if (process == null)
            {
                return null;
            }

            var output = process.StandardOutput.ReadToEndAsync();
            if (!process.WaitForExit(TimeoutMilliseconds))
            {
                process.Kill(entireProcessTree: true);
                return null;
            }

            return process.ExitCode == 0 && output.Wait(TimeoutMilliseconds) ? Convert.FromBase64String(output.Result.Trim()) : null;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or FormatException or IOException or AggregateException)
        {
            return null;
        }
    }
}
