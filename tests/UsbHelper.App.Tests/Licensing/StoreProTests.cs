using UsbHelper.App.Licensing;
using UsbHelper.App.Resources;
using UsbHelper.App.ViewModels;
using UsbHelper.Core.Diagnostics;
using static UsbHelper.App.Tests.Licensing.UnlockCodeTests;

namespace UsbHelper.App.Tests.Licensing;

/// <summary>The Store app's free add-on "USB-Helper Pro" (#724): owning it unlocks Pro, next to unlock codes.</summary>
public sealed class StoreProTests
{
    private sealed class FakeStore(bool? owned, bool? got = true) : IStorePro
    {
        public nint Window { get; private set; }

        public Task<bool?> OwnedAsync() => Task.FromResult(owned);

        public Task<bool?> GetAsync(nint window)
        {
            Window = window;
            return Task.FromResult(got);
        }
    }

    private static (CodeEntitlements Entitlements, UnlockViewModel Model) Unlock(IStorePro? store)
    {
        var entitlements = new CodeEntitlements(TestKeys, new SettingsViewModel(), new EventLog());
        return (entitlements, new UnlockViewModel(entitlements) { Store = store, Window = () => 42 });
    }

    [Fact]
    public async Task OwningTheAddOnUnlocksPro()
    {
        var (entitlements, model) = Unlock(new FakeStore(owned: true));

        await model.CheckStoreAsync();

        Assert.True(entitlements.IsUnlocked(Feature.Pro));
        Assert.True(model.FeaturesUnlocked);
        Assert.False(model.CanGetPro);
        Assert.Equal(Strings.UnlockedByStore, model.UnlockedText);
        Assert.Equal(Strings.UnlockedByStore, model.Message);
        Assert.Null(entitlements.LicensedTo); // the Store gives no email
        Assert.Equal("Purchased from the Microsoft Store", model.Message);
        Assert.True(model.StoreOwned);
        Assert.False(model.ShowsCodeEntry); // no email, code or Unlock; Remove shows only for a code
        Assert.False(model.IsUnlocked);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(null)] // the Store did not answer
    public async Task WithoutTheAddOnProStaysLockedAndTheButtonIsOffered(bool? owned)
    {
        var (entitlements, model) = Unlock(new FakeStore(owned));

        await model.CheckStoreAsync();

        Assert.False(entitlements.IsUnlocked(Feature.Pro));
        Assert.True(model.CanGetPro);
    }

    [Fact]
    public void OutsideTheStoreAppTheButtonGivesProForGood()
    {
        var settings = new SettingsViewModel();
        var entitlements = new CodeEntitlements(TestKeys, settings, new EventLog());
        var model = new UnlockViewModel(entitlements);
        var unlocked = false;
        model.Unlocked += (_, _) => unlocked = true;
        Assert.True(model.CanGetPro);

        model.GetProCommand.Execute(null);

        Assert.True(unlocked);
        Assert.False(model.CanGetPro);
        Assert.Null(entitlements.LicensedTo); // no email, no account
        Assert.Equal(Strings.UnlockedFree, model.UnlockedText);
        Assert.False(settings.OfferBetas); // betas stay a choice, never switched on by the button
        Assert.True(new CodeEntitlements(TestKeys, settings, new EventLog()).IsUnlocked(Feature.Pro));
    }

    [Fact]
    public async Task GettingTheAddOnUnlocksProInTheMainWindow()
    {
        var store = new FakeStore(owned: false, got: true);
        var (entitlements, model) = Unlock(store);
        var unlocked = false;
        model.Unlocked += (_, _) => unlocked = true;

        await model.GetStoreProAsync();

        Assert.Equal(42, store.Window);
        Assert.True(entitlements.IsUnlocked(Feature.Pro));
        Assert.True(unlocked);
    }

    [Theory]
    [InlineData(false, null)] // closed the Store's dialog: nothing to say
    [InlineData(null, "store")] // the Store could not be reached
    public async Task NotGettingTheAddOnKeepsProLocked(bool? got, string? message)
    {
        var (entitlements, model) = Unlock(new FakeStore(owned: false, got));

        await model.GetStoreProAsync();

        Assert.False(entitlements.IsUnlocked(Feature.Pro));
        Assert.Equal(message == null ? null : Strings.UnlockStoreFailed, model.Message);
    }

    [Fact]
    public async Task ACodeStillUnlocksInTheStoreApp()
    {
        var (entitlements, model) = Unlock(new FakeStore(owned: false));
        await model.CheckStoreAsync();
        model.Email = TestEmail;
        model.Code = TestCode;

        model.UnlockCommand.Execute(null);

        Assert.True(entitlements.IsUnlocked(Feature.Pro));
        Assert.Equal(TestEmail, entitlements.LicensedTo);
    }

    // Owner, 2026-12-09: purchased is purchased. Once the Store said owned, later starts unlock without asking it, and
    // nothing the Store says later locks Pro again.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [InlineData(null)]
    public async Task OnceOwnedItStaysUnlockedAtEveryStart(bool? laterAnswer)
    {
        var settings = new SettingsViewModel();
        var first = new UnlockViewModel(new CodeEntitlements(TestKeys, settings, new EventLog())) { Store = new FakeStore(owned: true) };
        await first.CheckStoreAsync();

        var entitlements = new CodeEntitlements(TestKeys, settings, new EventLog());
        Assert.True(entitlements.IsUnlocked(Feature.Pro)); // before the Store is asked
        var model = new UnlockViewModel(entitlements) { Store = new FakeStore(laterAnswer) };
        await model.CheckStoreAsync();

        Assert.True(entitlements.IsUnlocked(Feature.Pro));
        Assert.False(model.CanGetPro);
        Assert.Equal(Strings.UnlockedByStore, model.UnlockedText);
    }

    [Fact]
    public async Task GettingItIsRemembered()
    {
        var settings = new SettingsViewModel();
        var model = new UnlockViewModel(new CodeEntitlements(TestKeys, settings, new EventLog())) { Store = new FakeStore(owned: false, got: true) };

        await model.GetStoreProAsync();

        Assert.True(new CodeEntitlements(TestKeys, settings, new EventLog()).IsUnlocked(Feature.Pro));
    }

    [Fact]
    public async Task RemovingACodeKeepsTheStoreUnlock()
    {
        var (entitlements, model) = Unlock(new FakeStore(owned: true));
        await model.CheckStoreAsync();

        entitlements.Remove();

        Assert.True(entitlements.IsUnlocked(Feature.Pro));
    }

    [Fact]
    public void TheAddOnIsThePartnerCenterOne() => Assert.Equal("9N90V0QZ5Z9H", StorePro.StoreId);

    // The test host is the net10.0 build, which has no Store API.
    [Fact]
    public void OnlyTheWindowsBuildAsksTheStore() => Assert.Null(StorePro.Create());
}
