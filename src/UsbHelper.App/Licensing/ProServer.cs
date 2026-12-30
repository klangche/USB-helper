using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace UsbHelper.App.Licensing;

/// <summary>The code to type at GitHub, and where.</summary>
public sealed record DeviceSignIn(string UserCode, Uri Page, string DeviceCode, TimeSpan Interval, TimeSpan Expires);

/// <summary>What a sign-in gives: the GitHub account's verified email and the code signed for it.</summary>
public sealed record ProGrant(string Email, string Code);

/// <summary>Why a sign-in gave nothing, so the popup can say it.</summary>
public enum SignInProblem
{
    /// <summary>Something else; the general text.</summary>
    Failed,
    Expired,
    Declined,
    Offline,
    NoEmail,
    Blocked,
    ServerDown,
}

/// <summary>The grant, or why there is none.</summary>
public sealed record SignInResult(ProGrant? Grant, SignInProblem Problem = SignInProblem.Failed)
{
    public static SignInResult No(SignInProblem problem) => new(null, problem);
}

/// <summary>"Sign in with GitHub" for free Pro outside the Store, and the list of retired codes.</summary>
public interface IProServer
{
    /// <summary>Starts a sign-in; null when GitHub could not be reached.</summary>
    Task<DeviceSignIn?> StartAsync(CancellationToken cancel);

    /// <summary>Waits for the person to approve at GitHub.</summary>
    Task<SignInResult> FinishAsync(DeviceSignIn signIn, CancellationToken cancel);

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

    /// <summary>The wait between tries when the Pro server does not answer after GitHub approved.</summary>
    public TimeSpan RetryWait { get; init; } = TimeSpan.FromSeconds(3);

    public async Task<SignInResult> FinishAsync(DeviceSignIn signIn, CancellationToken cancel)
    {
        var wait = signIn.Interval;
        var reached = true;
        for (var waited = TimeSpan.Zero; waited < signIn.Expires; waited += wait)
        {
            await Task.Delay(wait, cancel);
            using var reply = await PostFormAsync("https://github.com/login/oauth/access_token", cancel,
                ("client_id", clientId), ("device_code", signIn.DeviceCode), ("grant_type", "urn:ietf:params:oauth:grant-type:device_code"));
            reached = reply != null;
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
                return SignInResult.No(error switch
                {
                    "expired_token" => SignInProblem.Expired,
                    "access_denied" => SignInProblem.Declined,
                    _ => SignInProblem.Failed,
                });
            }
        }
        return SignInResult.No(reached ? SignInProblem.Expired : SignInProblem.Offline);
    }

    public async Task<IReadOnlyList<string>?> RetiredAsync(CancellationToken cancel)
    {
        using var reply = await SendAsync(new HttpRequestMessage(HttpMethod.Get, new Uri(server, "/retired")), cancel);
        return reply?.RootElement.TryGetProperty("hashes", out var hashes) == true
            ? [.. hashes.EnumerateArray().Select(hash => hash.GetString()!)]
            : null;
    }

    // The token stays good, so a server that fails for a moment is asked again instead of making the person start over.
    private async Task<SignInResult> GrantAsync(string token, CancellationToken cancel)
    {
        var body = $"{{\"token\":\"{JsonEncodedText.Encode(token)}\"}}";
        for (var tries = 1; ; tries++)
        {
            var (status, reply) = await AskAsync(new HttpRequestMessage(HttpMethod.Post, new Uri(server, "/pro"))
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            }, cancel);
            using (reply)
            {
                if (reply?.RootElement is { } json)
                {
                    if (status == HttpStatusCode.OK && json.TryGetProperty("email", out var email) && json.TryGetProperty("code", out var code))
                    {
                        return new SignInResult(new ProGrant(email.GetString()!, code.GetString()!));
                    }
                    var error = json.TryGetProperty("error", out var e) ? e.GetString() : null;
                    if (status == HttpStatusCode.Forbidden && error == "this user is retired")
                    {
                        return SignInResult.No(SignInProblem.Blocked);
                    }
                    if (error is "no verified email on the GitHub account" or "GitHub gave no email")
                    {
                        return SignInResult.No(SignInProblem.NoEmail);
                    }
                }
            }
            if (tries == 3)
            {
                return SignInResult.No(SignInProblem.ServerDown);
            }
            await Task.Delay(RetryWait, cancel);
        }
    }

    private Task<JsonDocument?> PostFormAsync(string address, CancellationToken cancel, params (string Name, string Value)[] fields) =>
        SendAsync(new HttpRequestMessage(HttpMethod.Post, address)
        {
            Content = new FormUrlEncodedContent(fields.Select(field => KeyValuePair.Create(field.Name, field.Value))),
        }, cancel);

    private async Task<JsonDocument?> SendAsync(HttpRequestMessage request, CancellationToken cancel)
    {
        var (status, reply) = await AskAsync(request, cancel);
        if ((int)status is >= 200 and < 300)
        {
            return reply;
        }
        reply?.Dispose();
        return null;
    }

    // Status 0 and no reply when nothing answered.
    private async Task<(HttpStatusCode Status, JsonDocument? Reply)> AskAsync(HttpRequestMessage request, CancellationToken cancel)
    {
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.UserAgent.ParseAdd("usb-helper");
        try
        {
            using (request)
            using (var response = await http.SendAsync(request, cancel))
            {
                return (response.StatusCode, JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancel)));
            }
        }
        catch (Exception e) when (e is HttpRequestException or JsonException || (e is OperationCanceledException && !cancel.IsCancellationRequested))
        {
            return (0, null);
        }
    }
}
