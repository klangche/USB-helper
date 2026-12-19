using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace UsbHelper.Core.AvTest;

/// <summary>How a test run ends by itself (#901): after some minutes, at a time of day, or never (until Stop).</summary>
public enum TestTargetKind
{
    None,
    Minutes,
    EndAt,
}

/// <summary>
/// The target time of a test run, for a walk-away run (#901). <see cref="Minutes"/> counts from the start;
/// <see cref="EndAt"/> is a time of day, today, or tomorrow when that time has already passed.
/// </summary>
public sealed record TestTarget(TestTargetKind Kind, int Minutes, TimeSpan EndAt)
{
    /// <summary>No target: the run goes on until Stop.</summary>
    public static TestTarget None { get; } = new(TestTargetKind.None, 0, TimeSpan.Zero);

    /// <summary>The longest target: a day, so a time of day never means "next week".</summary>
    public const int MaxMinutes = 24 * 60;

    /// <summary>When the run should end, for a run started at <paramref name="start"/> (local time); null for no target.</summary>
    public DateTimeOffset? Deadline(DateTimeOffset start)
    {
        switch (Kind)
        {
            case TestTargetKind.Minutes when Minutes > 0:
                return start.AddMinutes(Math.Min(Minutes, MaxMinutes));
            case TestTargetKind.EndAt:
                var local = start.ToLocalTime();
                var today = new DateTimeOffset(local.Year, local.Month, local.Day, 0, 0, 0, local.Offset).Add(EndAt);
                return today > start ? today : today.AddDays(1);
            default:
                return null;
        }
    }

    /// <summary>"15 min", "until 14:30", or "until stopped".</summary>
    public string Describe() => Kind switch
    {
        TestTargetKind.Minutes when Minutes > 0 => string.Create(CultureInfo.InvariantCulture, $"{Minutes} min"),
        TestTargetKind.EndAt => string.Create(CultureInfo.InvariantCulture, $"until {EndAt:hh\\:mm}"),
        _ => "until stopped",
    };
}

/// <summary>
/// A finished test run, kept for the PDF report (#901): when it ran, its target, how long it really took, what each test
/// found, and a fingerprint of the setup and room it ran in, so results from another room are not printed by mistake.
/// </summary>
/// <param name="Start">When it started.</param>
/// <param name="End">When it stopped, by the target or by Stop.</param>
/// <param name="Target">The target as <see cref="TestTarget.Describe"/> wrote it.</param>
/// <param name="Lines">The results, one line each, in the order they came.</param>
/// <param name="Fingerprint">See <see cref="Code"/>.</param>
/// <param name="Room">The room name when it ran; null when none was entered.</param>
public sealed record TestRun(DateTimeOffset Start, DateTimeOffset End, string Target, IReadOnlyList<string> Lines, string Fingerprint, string? Room)
{
    /// <summary>How long it ran.</summary>
    public TimeSpan Total => End - Start;

    /// <summary>"1 h 05 min 09 s": hours, minutes and seconds.</summary>
    public static string Duration(TimeSpan total)
    {
        var seconds = (long)Math.Round(Math.Max(0, total.TotalSeconds));
        return string.Create(CultureInfo.InvariantCulture, $"{seconds / 3600} h {seconds / 60 % 60:00} min {seconds % 60:00} s");
    }

    /// <summary>
    /// A short code for the connected setup and the room: a hash of the room name and the sorted ids and names of the
    /// devices. Device ids carry the serial number where the system gives one, so two rooms with the same models still
    /// differ; the code itself holds no readable serial number.
    /// </summary>
    public static string Code(string? room, IEnumerable<(string Id, string Name)> devices)
    {
        var text = new StringBuilder((room ?? "").Trim().ToUpperInvariant());
        foreach (var (id, name) in devices.OrderBy(device => device.Id, StringComparer.Ordinal))
        {
            text.Append('\n').Append(id).Append('|').Append(name);
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())))[..16];
    }

    /// <summary>How long ago the run ended, at which point it is old enough to ask about even when the setup matches.</summary>
    public static readonly TimeSpan Stale = TimeSpan.FromHours(12);
}
