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
    // Channels are the percent of each channel, left to right; empty when the volume line is not read.
    internal sealed record Sink(string Name, string Description, IReadOnlyList<int> Channels)
    {
        // The loudest channel, as the desktop's slider shows it. Over-amplification (above 100%) is the top of the app's scale.
        public double? Level => Channels.Count > 0 ? Math.Min(1, Channels.Max() / 100.0) : null;
    }

    private static readonly Lock Gate = new();
    private static readonly Dictionary<string, Sink> Known = [];
    private static readonly Dictionary<string, double> Pending = [];
    private static bool writing;

    public static double? Get(string name)
    {
        lock (Gate)
        {
            // A write still on its way is what the volume is about to be.
            if (Pending.TryGetValue(name, out var level))
            {
                return level;
            }
        }
        return Find(name)?.Level;
    }

    /// <summary>
    /// Queues the new volume and returns at once, so the window never waits for pactl: only the latest level is written.
    /// False when there is no such output, or the last write to it failed.
    /// </summary>
    public static bool Set(string name, double level)
    {
        bool known;
        lock (Gate)
        {
            known = Known.ContainsKey(name);
        }
        if (!known && Find(name)?.Level == null)
        {
            return false;
        }
        lock (Gate)
        {
            Pending[name] = Math.Clamp(level, 0, 1);
            if (!writing)
            {
                writing = true;
                _ = Task.Run(Write);
            }
        }
        return true;
    }

    private static void Write()
    {
        while (true)
        {
            string name;
            double level;
            Sink? sink;
            lock (Gate)
            {
                if (Pending.Count == 0)
                {
                    writing = false;
                    return;
                }
                (name, level) = Pending.First();
                Known.TryGetValue(name, out sink);
            }
            var written = sink != null && Run(Arguments(sink, level)) != null;
            lock (Gate)
            {
                if (!written)
                {
                    Known.Remove(name);
                }
                // A newer level that arrived meanwhile stays queued.
                if (!written || Pending[name] == level)
                {
                    Pending.Remove(name);
                }
            }
        }
    }

    // One percent per channel, scaled from the loudest, so the person's left/right balance stays.
    internal static string[] Arguments(Sink sink, double level)
    {
        var loudest = sink.Channels.Count > 0 ? sink.Channels.Max() : 0;
        var percents = loudest == 0 ? [level * 100] : sink.Channels.Select(channel => level * 100 * channel / loudest);
        return ["set-sink-volume", sink.Name, .. percents.Select(value => Math.Round(value).ToString(CultureInfo.InvariantCulture) + "%")];
    }

    private static Sink? Find(string name)
    {
        var sink = Run("list", "sinks") is { } text ? Parse(text).FirstOrDefault(found => found.Description == name) : null;
        lock (Gate)
        {
            if (sink == null)
            {
                Known.Remove(name);
            }
            // At zero the balance can no longer be read: the one seen before is kept.
            else if (!Known.TryGetValue(name, out var before) || before.Name != sink.Name || sink.Level > 0)
            {
                Known[name] = sink;
            }
        }
        return sink;
    }

    // The blocks of "pactl list sinks": "Sink #52", then indented "Name:", "Description:" and
    // "Volume: front-left: 42341 /  65% / -11.35 dB, ...". Each channel has its own percent.
    internal static IReadOnlyList<Sink> Parse(string text)
    {
        var sinks = new List<Sink>();
        foreach (var block in Regex.Split(text, @"^Sink #", RegexOptions.Multiline).Skip(1))
        {
            var name = Line(block, "Name");
            var description = Line(block, "Description");
            if (name != null && description != null)
            {
                sinks.Add(new Sink(name, description, [.. Regex.Matches(Line(block, "Volume") ?? "", @"(\d+)%")
                    .Select(percent => int.Parse(percent.Groups[1].Value, CultureInfo.InvariantCulture))]));
            }
        }
        return sinks;
    }

    private static string? Line(string block, string key) =>
        Regex.Match(block, $@"^\t{key}: (.*)$", RegexOptions.Multiline) is { Success: true } match ? match.Groups[1].Value.Trim() : null;

    // The output of pactl in English; null when it is missing, fails or does not answer within a second.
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
            if (!process.WaitForExit(1000))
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
