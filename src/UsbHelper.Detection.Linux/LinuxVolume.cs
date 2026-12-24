using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;

namespace UsbHelper.Detection.Linux;

/// <summary>
/// The system volume of an output by its name, through <c>pactl</c> (PulseAudio, and PipeWire's pulse server): the same
/// volume as the desktop's sound settings. The name is the sink's description, which is what the audio library lists.
/// Without pactl or such an output: null or false, and the caller says it cannot be set.
/// </summary>
public static class LinuxVolume
{
    internal sealed record Sink(string Name, string Description, double? Level);

    public static double? Get(string name) => Find(name)?.Level;

    public static bool Set(string name, double level) =>
        Find(name) is { } sink
        && Run("set-sink-volume", sink.Name, Math.Round(Math.Clamp(level, 0, 1) * 100).ToString(CultureInfo.InvariantCulture) + "%") != null;

    private static Sink? Find(string name) => Run("list", "sinks") is { } text
        ? Parse(text).FirstOrDefault(sink => sink.Description == name)
        : null;

    // The blocks of "pactl list sinks": "Sink #52", then indented "Name:", "Description:" and
    // "Volume: front-left: 42341 /  65% / -11.35 dB, ...". The first channel's percent is the level.
    internal static IReadOnlyList<Sink> Parse(string text)
    {
        var sinks = new List<Sink>();
        foreach (var block in Regex.Split(text, @"^Sink #", RegexOptions.Multiline).Skip(1))
        {
            var name = Line(block, "Name");
            var description = Line(block, "Description");
            if (name != null && description != null)
            {
                var percent = Regex.Match(Line(block, "Volume") ?? "", @"(\d+)%");
                sinks.Add(new Sink(name, description, percent.Success
                    ? Math.Min(1, int.Parse(percent.Groups[1].Value, CultureInfo.InvariantCulture) / 100.0)
                    : null));
            }
        }
        return sinks;
    }

    private static string? Line(string block, string key) =>
        Regex.Match(block, $@"^\t{key}: (.*)$", RegexOptions.Multiline) is { Success: true } match ? match.Groups[1].Value.Trim() : null;

    // The output of pactl in English; null when it is missing, fails or does not answer within two seconds.
    private static string? Run(params string[] arguments)
    {
        var start = new ProcessStartInfo("pactl", arguments) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        start.Environment["LC_ALL"] = "C";
        try
        {
            using var process = Process.Start(start);
            if (process == null)
            {
                return null;
            }
            var output = process.StandardOutput.ReadToEndAsync();
            _ = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(2000))
            {
                process.Kill();
                return null;
            }
            return process.ExitCode == 0 ? output.GetAwaiter().GetResult() : null;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            return null;
        }
    }
}
