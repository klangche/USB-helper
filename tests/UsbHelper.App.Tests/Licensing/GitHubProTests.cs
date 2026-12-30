using System.Buffers.Text;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using UsbHelper.App.Licensing;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.Diagnostics;
using static UsbHelper.App.Tests.Licensing.UnlockCodeTests;

namespace UsbHelper.App.Tests.Licensing;

/// <summary>Free Pro outside the Store by GitHub sign-in, with signed codes that can be retired one by one.</summary>
public sealed class GitHubProTests
{
    private const string Email = "someone@example.com";
    private static readonly ECDsa Key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private static readonly byte[] Public = Key.ExportSubjectPublicKeyInfo();

    private static string Signed(string email) => SignedCode.Prefix + Base64Url.EncodeToString(
        [1, .. Key.SignData(Encoding.UTF8.GetBytes($"USBH3|{email}|1"), HashAlgorithmName.SHA256)]);

    private static string Hash(string code) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(code)));

    private sealed class FakeServer(ProGrant? grant, IReadOnlyList<string>? retired = null) : IProServer
    {
        public Task<DeviceSignIn?> StartAsync(CancellationToken cancel) => Task.FromResult<DeviceSignIn?>(
            new DeviceSignIn("AB12-CD34", new Uri("https://github.com/login/device"), "d", TimeSpan.Zero, TimeSpan.FromMinutes(1)));

        /// <summary>Set to hold the sign-in open, as while the person is at GitHub.</summary>
        public TaskCompletionSource<ProGrant?>? Approval { get; init; }

        public SignInProblem Problem { get; set; } = SignInProblem.Failed;

        public async Task<SignInResult> FinishAsync(DeviceSignIn signIn, CancellationToken cancel) =>
            new(Approval != null ? await Approval.Task : grant, Problem);

        public Task<IReadOnlyList<string>?> RetiredAsync(CancellationToken cancel) => Task.FromResult(retired);
    }

    private static CodeEntitlements Entitlements(SettingsViewModel settings) => new(TestKeys, settings, new EventLog(), publicKey: Public);

    [Fact]
    public void ASignedCodeUnlocksOnlyItsOwnEmail()
    {
        Assert.Equal(1, SignedCode.Verify(Public, " SomeOne@example.com ", Signed(Email)));
        Assert.Null(SignedCode.Verify(Public, "other@example.com", Signed(Email)));
        Assert.Null(SignedCode.Verify([], Email, Signed(Email)));
        Assert.Null(SignedCode.Verify(Public, Email, "UH2-not a code"));
    }

    [Fact]
    public async Task SigningInUnlocksForGoodAndLeavesBetasOff()
    {
        var settings = new SettingsViewModel();
        var model = new UnlockViewModel(Entitlements(settings)) { Server = new FakeServer(new ProGrant(Email, Signed(Email))) };
        Uri? opened = null;
        model.OpenLink = page => opened = page;

        await model.SignInAsync();

        Assert.Null(opened); // the person opens GitHub, after seeing the code
        Assert.False(model.IsWaiting);
        Assert.True(model.FeaturesUnlocked);
        Assert.False(model.CanSignIn);
        Assert.False(settings.OfferBetas);
        Assert.True(Entitlements(settings).IsUnlocked(Feature.Pro)); // offline at the next start
    }

    [Fact]
    public async Task TheCodeShowsFirstAndGitHubOpensWhenAsked()
    {
        var server = new FakeServer(grant: null) { Approval = new TaskCompletionSource<ProGrant?>() };
        var model = new UnlockViewModel(Entitlements(new SettingsViewModel())) { Server = server };
        Uri? opened = null;
        model.OpenLink = page => opened = page;

        var signingIn = model.SignInAsync();

        Assert.True(model.IsWaiting);
        Assert.NotNull(model.UserCode);
        Assert.True(model.IsWaiting);
        Assert.Null(opened);
        model.OpenGitHubCommand.Execute(null);
        Assert.Equal("https://github.com/login/device", opened?.ToString());

        model.CancelSignInCommand.Execute(null);
        Assert.False(model.IsWaiting);
        Assert.False(model.IsWaiting);
        server.Approval.SetCanceled();
        await signingIn;
        Assert.Null(model.Message);
    }

    [Fact]
    public async Task AFailedSignInStaysLockedAndTheStoreAppHasNoGitHubButton()
    {
        var model = new UnlockViewModel(Entitlements(new SettingsViewModel())) { Server = new FakeServer(grant: null) };

        await model.SignInAsync();

        Assert.False(model.FeaturesUnlocked);
        Assert.Equal(Resources.Strings.UnlockSignInFailed, model.Message);
        model.Store = new NoStore();
        Assert.False(model.CanSignIn);
    }

    [Theory]
    [InlineData(true)] // a signed code
    [InlineData(false)] // an older one, typed in lower case
    public async Task ARetiredCodeLocksAndStaysLockedOffline(bool signed)
    {
        var settings = new SettingsViewModel();
        var entitlements = Entitlements(settings);
        var (email, typed) = signed ? (Email, Signed(Email)) : (TestEmail, TestCode.ToLowerInvariant());
        Assert.Equal(UnlockResult.Unlocked, entitlements.Unlock(email, typed));
        var retired = Hash(signed ? typed : UnlockCode.Canonical(typed)!);

        await new UnlockViewModel(entitlements) { Server = new FakeServer(null, [retired]) }.CheckRetiredAsync();

        Assert.False(entitlements.IsUnlocked(Feature.Pro));
        Assert.False(Entitlements(settings).IsUnlocked(Feature.Pro));
        Assert.Equal(UnlockResult.NoMatch, entitlements.Unlock(email, typed.Insert(10, " "))); // retyped differently

        // Unblocked: the next start finds the list without it, and the saved code unlocks again.
        await new UnlockViewModel(entitlements) { Server = new FakeServer(null, []) }.CheckRetiredAsync();
        Assert.True(entitlements.IsUnlocked(Feature.Pro));
    }

    [Theory]
    [InlineData(SignInProblem.Expired, true)]
    [InlineData(SignInProblem.Declined, true)]
    [InlineData(SignInProblem.ServerDown, true)]
    [InlineData(SignInProblem.Blocked, false)]
    public async Task AFailedSignInSaysWhyAndWhetherToTryAgain(SignInProblem why, bool again)
    {
        var model = new UnlockViewModel(Entitlements(new SettingsViewModel())) { Server = new FakeServer(grant: null) { Problem = why } };

        await model.SignInAsync();

        Assert.Equal(why, model.Problem);
        Assert.Equal(again, model.CanRetry);
        Assert.Equal(model.ProblemText, model.Message);
        Assert.False(model.IsWaiting);
        Assert.False(model.IsStarting);
        Assert.Equal(why == SignInProblem.Expired ? Resources.Strings.UnlockNewCode : Resources.Strings.UnlockRetry, model.RetryText);
    }

    [Theory]
    [InlineData("""{"error":"expired_token"}""", null, SignInProblem.Expired)]
    [InlineData("""{"error":"access_denied"}""", null, SignInProblem.Declined)]
    [InlineData("""{"access_token":"t"}""", "403 this user is retired", SignInProblem.Blocked)]
    [InlineData("""{"access_token":"t"}""", "403 no verified email on the GitHub account", SignInProblem.NoEmail)]
    [InlineData("""{"access_token":"t"}""", "500 broken", SignInProblem.ServerDown)]
    public async Task EachAnswerGivesItsOwnProblem(string github, string? pro, SignInProblem expected)
    {
        var replies = new Queue<(int, string)>([(200, github)]);
        if (pro != null)
        {
            var reply = (int.Parse(pro[..3], CultureInfo.InvariantCulture), $$"""{"error":"{{pro[4..]}}"}""");
            replies.Enqueue(reply);
            replies.Enqueue(reply);
            replies.Enqueue(reply);
        }
        var server = new ProServer("id", new Uri("https://pro.example"), new Answers(replies)) { RetryWait = TimeSpan.Zero };

        var result = await server.FinishAsync(
            new DeviceSignIn("u", new Uri("https://github.com/login/device"), "d", TimeSpan.FromMilliseconds(1), TimeSpan.FromMinutes(1)), CancellationToken.None);

        Assert.Null(result.Grant);
        Assert.Equal(expected, result.Problem);
    }

    [Fact]
    public async Task AServerThatFailsForAMomentIsAskedAgain()
    {
        var replies = new Queue<(int, string)>([(200, """{"access_token":"t"}"""), (500, "oops"), (200, $$"""{"email":"{{Email}}","code":"c"}""")]);
        var server = new ProServer("id", new Uri("https://pro.example"), new Answers(replies)) { RetryWait = TimeSpan.Zero };

        var result = await server.FinishAsync(
            new DeviceSignIn("u", new Uri("https://github.com/login/device"), "d", TimeSpan.FromMilliseconds(1), TimeSpan.FromMinutes(1)), CancellationToken.None);

        Assert.Equal(new ProGrant(Email, "c"), result.Grant);
    }

    private sealed class Answers(Queue<(int Status, string Body)> replies) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var (status, body) = replies.Dequeue();
            return Task.FromResult(new HttpResponseMessage((System.Net.HttpStatusCode)status) { Content = new StringContent(body) });
        }
    }

    [Fact]
    public async Task GitHubsDeviceFlowSendsTheTokenToTheServerOnce()
    {
        var replies = new Queue<string>([
            """{"device_code":"d","user_code":"AB12-CD34","interval":0,"expires_in":60}""",
            """{"error":"authorization_pending"}""",
            """{"access_token":"t"}""",
            $$"""{"email":"{{Email}}","code":"c"}""",
        ]);
        var asked = new List<string>();
        var server = new ProServer("id", new Uri("https://pro.example"), new Replies(replies, asked));

        var signIn = await server.StartAsync(CancellationToken.None);
        // An interval of 0 would never expire.
        var grant = await server.FinishAsync(signIn! with { Interval = TimeSpan.FromMilliseconds(1) }, CancellationToken.None);

        Assert.Equal(new ProGrant(Email, "c"), grant.Grant);
        Assert.Equal("https://pro.example/pro", asked[^1]);
    }

    private sealed class Replies(Queue<string> replies, List<string> asked) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            asked.Add(request.RequestUri!.ToString());
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(replies.Dequeue()) });
        }
    }

    private sealed class NoStore : IStorePro
    {
        public Task<bool?> OwnedAsync() => Task.FromResult<bool?>(false);

        public Task<bool?> GetAsync(nint window) => Task.FromResult<bool?>(false);
    }
}
