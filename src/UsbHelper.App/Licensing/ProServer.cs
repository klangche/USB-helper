using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace UsbHelper.App.Licensing;

/// <summary>The code to type at GitHub, and where.</summary>
public sealed record DeviceSignIn(string UserCode, Uri Page, string DeviceCode, TimeSpan Interval, TimeSpan Expires);

/// <summary>What a sign-in gives: the GitHub account's verified email and the code signed for it.</summary>
public sealed record ProGrant(string Email, string Code);

/// <summary>"Sign in with GitHub" for free Pro outside the Store, and the list of retired codes.</summary>
public interface IProServer
{
    /// <summary>Starts a sign-in; null when GitHub could not be reached.</summary>
    Task<DeviceSignIn?> StartAsync(CancellationToken cancel);

    /// <summary>Waits for the person to approve at GitHub; null when refused, expired or unreachable.</summary>
    Task<ProGrant?> FinishAsync(DeviceSignIn signIn, CancellationToken cancel);

    /// <summary>The SHA-256 of every retired code; null when the server could not be reached.</summary>
    Task<IReadOnlyList<string>?> RetiredAsync(CancellationToken cancel);
}

/// <summary>
/// GitHub's device flow (no secret in the app, scope user:email only), then one call to the Pro server with the token.
/// The server is in the maintainer's private repository; its public values below come from its pro-app.json.
/// </summary>
public sealed class ProServer(string clientId, Uri server, HttpMessageHandler? handler = null) : IProServer
{
    private const string ClientId = "Ov23lie2n81PPFwcIjul";
    private const string ServerUrl = "https://usbhelper-pro.usb-helper.workers.dev";
    private const string PublicKeyText = "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEoHRGgdDMtx/x57OUq5GppYMrBE8vUJnB6fDw6rWsDWsr47qe0CuvxeXJcFna6rW/tde4o1LOmPtS2bUTdl/fMA==";

    private readonly HttpClient http = new(handler ?? new HttpClientHandler()) { Timeout = TimeSpan.FromSeconds(20) };

    /// <summary>The key that checks <see cref="SignedCode"/>s; empty until the server is set up.</summary>
    public static byte[] PublicKey => Convert.FromBase64String(PublicKeyText);

    /// <summary>The server of this build; null while it is not set up.</summary>
    public static IProServer? Create() =>
        ClientId.Length > 0 && ServerUrl.Length > 0 ? new ProServer(ClientId, new Uri(ServerUrl)) : null;

    public async Task<DeviceSignIn?> StartAsync(CancellationToken cancel)
    {
        using var reply = await PostFormAsync("https://github.com/login/device/code", cancel,
            ("client_id", clientId), ("scope", "user:email"));
        if (reply?.RootElement is not { } json || !json.TryGetProperty("device_code", out var device))
        {
            return null;
        }
        // The page is fixed: never open whatever address a reply names.
        return new DeviceSignIn(json.GetProperty("user_code").GetString()!, new Uri("https://github.com/login/device"), device.GetString()!,
            TimeSpan.FromSeconds(json.GetProperty("interval").GetInt32()), TimeSpan.FromSeconds(json.GetProperty("expires_in").GetInt32()));
    }

    public async Task<ProGrant?> FinishAsync(DeviceSignIn signIn, CancellationToken cancel)
    {
        var wait = signIn.Interval;
        for (var waited = TimeSpan.Zero; waited < signIn.Expires; waited += wait)
        {
            await Task.Delay(wait, cancel);
            using var reply = await PostFormAsync("https://github.com/login/oauth/access_token", cancel,
                ("client_id", clientId), ("device_code", signIn.DeviceCode), ("grant_type", "urn:ietf:params:oauth:grant-type:device_code"));
            if (reply == null)
            {
                continue; // a dropped connection: ask again
            }
            if (reply.RootElement.TryGetProperty("access_token", out var token))
            {
                return await GrantAsync(token.GetString()!, cancel);
            }
            var error = reply.RootElement.TryGetProperty("error", out var e) ? e.GetString() : null;
            if (error == "slow_down")
            {
                wait += TimeSpan.FromSeconds(5);
            }
            else if (error != "authorization_pending")
            {
                return null;
            }
        }
        return null;
    }

    public async Task<IReadOnlyList<string>?> RetiredAsync(CancellationToken cancel)
    {
        using var reply = await SendAsync(new HttpRequestMessage(HttpMethod.Get, new Uri(server, "/retired")), cancel);
        return reply?.RootElement.TryGetProperty("hashes", out var hashes) == true
            ? [.. hashes.EnumerateArray().Select(hash => hash.GetString()!)]
            : null;
    }

    private async Task<ProGrant?> GrantAsync(string token, CancellationToken cancel)
    {
        var body = $"{{\"token\":\"{JsonEncodedText.Encode(token)}\"}}";
        using var reply = await SendAsync(new HttpRequestMessage(HttpMethod.Post, new Uri(server, "/pro"))
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        }, cancel);
        return reply?.RootElement is { } json && json.TryGetProperty("email", out var email) && json.TryGetProperty("code", out var code)
            ? new ProGrant(email.GetString()!, code.GetString()!)
            : null;
    }

    private Task<JsonDocument?> PostFormAsync(string address, CancellationToken cancel, params (string Name, string Value)[] fields) =>
        SendAsync(new HttpRequestMessage(HttpMethod.Post, address)
        {
            Content = new FormUrlEncodedContent(fields.Select(field => KeyValuePair.Create(field.Name, field.Value))),
        }, cancel);

    private async Task<JsonDocument?> SendAsync(HttpRequestMessage request, CancellationToken cancel)
    {
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.UserAgent.ParseAdd("usb-helper");
        try
        {
            using (request)
            using (var response = await http.SendAsync(request, cancel))
            {
                return response.IsSuccessStatusCode ? JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancel)) : null;
            }
        }
        catch (Exception e) when (e is HttpRequestException or JsonException || (e is OperationCanceledException && !cancel.IsCancellationRequested))
        {
            return null;
        }
    }
}
