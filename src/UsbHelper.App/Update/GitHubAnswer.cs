using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace UsbHelper.App.Update;

/// <summary>
/// What to say when GitHub refuses a request: <see cref="Reason"/> for a person, <see cref="Detail"/> for the log (the
/// status, the requests left, when the limit ends and GitHub's short message, without the address it names).
/// </summary>
public sealed partial record GitHubAnswer(string Reason, string Detail)
{
    /// <summary>The line for the log.</summary>
    public string Logged => Detail.Length == 0 ? Reason : $"{Reason} ({Detail})";

    public static async Task<GitHubAnswer> ReadAsync(HttpResponseMessage response, CancellationToken cancel)
    {
        var status = $"GitHub answered {(int)response.StatusCode} {response.StatusCode}";
        var left = Header(response, "X-RateLimit-Remaining");
        string? time = null;
        // Within what a date can hold: the header is whatever the network sent.
        if (long.TryParse(Header(response, "X-RateLimit-Reset"), NumberStyles.None, CultureInfo.InvariantCulture, out var reset) && reset < 250_000_000_000)
        {
            time = DateTimeOffset.FromUnixTimeSeconds((reset + 59) / 60 * 60).ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture);
        }
        // GitHub's hourly limit without a sign-in, which everyone behind one internet address shares.
        var limited = response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests && left == "0" && time != null;
        var detail = new List<string>();
        if (limited)
        {
            detail.Add(status);
        }
        if (left != null)
        {
            detail.Add($"requests left: {left}");
        }
        if (time != null)
        {
            detail.Add($"limit resets {time}");
        }
        if (await MessageAsync(response, cancel) is { } message)
        {
            detail.Add(message);
        }
        return new(limited ? $"too many checks from this network. Try again after {time}" : status, string.Join(", ", detail));
    }

    private static string? Header(HttpResponseMessage response, string name) =>
        response.Headers.TryGetValues(name, out var values) ? values.FirstOrDefault() : null;

    private static async Task<string?> MessageAsync(HttpResponseMessage response, CancellationToken cancel)
    {
        try
        {
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancel));
            var text = json.RootElement.GetProperty("message").GetString();
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }
            text = Address().Replace(text, "this address");
            return text.Length > 100 ? text[..100] : text;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException or HttpRequestException or IOException)
        {
            return null; // no message to add
        }
    }

    // An IPv4 or IPv6 address, so that the log, which people send on, holds none.
    [GeneratedRegex(@"(\d{1,3}\.){3}\d{1,3}|([0-9A-Fa-f]{0,4}:){2,}[0-9A-Fa-f.]*[0-9A-Fa-f]")]
    private static partial Regex Address();
}
