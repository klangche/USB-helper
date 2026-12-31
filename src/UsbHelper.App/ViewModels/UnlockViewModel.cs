using System.Globalization;
using UsbHelper.App.Licensing;
using UsbHelper.App.Resources;

namespace UsbHelper.App.ViewModels;

/// <summary>
/// The unlock popup (#234, #238): the email and unlock code, Unlock and Remove code; and what the top bar and the status line show about it.
/// </summary>
public sealed class UnlockViewModel : ObservableObject
{
    private readonly CodeEntitlements entitlements;
    private IStorePro? store;
    private bool buying;
    private IProServer? server;
    private CancellationTokenSource? signingIn;
    private DeviceSignIn? waiting;
    private SignInProblem? problem;
    private string email = "";
    private string code = "";
    private string? message;

    public UnlockViewModel(CodeEntitlements entitlements)
    {
        this.entitlements = entitlements;
        UnlockCommand = new RelayCommand(Unlock);
        RemoveCommand = new RelayCommand(Remove);
        GetStoreProCommand = new RelayCommand(() => _ = GetStoreProAsync());
        OpenGitHubCommand = new RelayCommand(() =>
        {
            if (waiting != null)
            {
                OpenLink(waiting.Page);
            }
        });
        CancelSignInCommand = new RelayCommand(CancelSignIn);
        CreateAccountCommand = new RelayCommand(() => OpenLink(new Uri("https://github.com/signup")));
        message = ShownMessage();
    }

    /// <summary>The Store's add-on "USB-Helper Pro" (#724): set in the Store app only, so only there is it offered.</summary>
    public IStorePro? Store
    {
        get => store;
        set
        {
            store = value;
            OnPropertyChanged(nameof(CanGetStorePro));
            OnPropertyChanged(nameof(CanSignIn));
            OnPropertyChanged(nameof(ShowsKeyMenu));
        }
    }

    /// <summary>The main window's native handle, for the Store's dialog.</summary>
    public Func<nint> Window { get; set; } = () => 0;

    /// <summary>The Pro server for "Sign in with GitHub" outside the Store; null until it is set up.</summary>
    public IProServer? Server
    {
        get => server;
        set
        {
            server = value;
            OnPropertyChanged(nameof(CanGetStorePro));
            OnPropertyChanged(nameof(CanSignIn));
        }
    }

    /// <summary>True in the Store app while Pro is locked: Settings shows "Get USB-Helper Pro".</summary>
    public bool CanGetStorePro => store != null && !FeaturesUnlocked;

    /// <summary>True outside the Store while Pro is locked. The Store app gets Pro only from the Store.</summary>
    public bool CanSignIn => store == null && server != null && !FeaturesUnlocked;

    public RelayCommand GetStoreProCommand { get; }

    /// <summary>True while Microsoft's purchase window is asked for, so it is not asked for twice.</summary>
    public bool IsBuying
    {
        get => buying;
        private set => SetField(ref buying, value);
    }

    /// <summary>Clears what an earlier try left, before the popup opens.</summary>
    public void ResetStore()
    {
        Message = null;
    }

    /// <summary>"Create a GitHub account".</summary>
    public RelayCommand CreateAccountCommand { get; }

    /// <summary>The code to type at GitHub while a sign-in waits for it; null otherwise.</summary>
    public string? UserCode => waiting?.UserCode;

    public bool IsWaiting => waiting != null;

    /// <summary>Between pressing sign in and the code arriving.</summary>
    public bool IsStarting => waiting == null && problem == null;

    /// <summary>Why the last sign-in gave nothing; null while one runs.</summary>
    public SignInProblem? Problem
    {
        get => problem;
        private set
        {
            problem = value;
            OnPropertyChanged(nameof(Problem));
            OnPropertyChanged(nameof(ProblemText));
            OnPropertyChanged(nameof(CanRetry));
            OnPropertyChanged(nameof(HasNoProblem));
            OnPropertyChanged(nameof(RetryText));
            OnPropertyChanged(nameof(IsStarting));
        }
    }

    public bool HasNoProblem => problem == null;

    /// <summary>Every problem but a block can be tried again.</summary>
    public bool CanRetry => problem is not (null or SignInProblem.Blocked);

    public string RetryText => problem == SignInProblem.Expired ? Strings.UnlockNewCode : Strings.UnlockRetry;

    public string? ProblemText => problem switch
    {
        null => null,
        SignInProblem.Expired => Strings.UnlockCodeExpired,
        SignInProblem.Declined => Strings.UnlockDeclined,
        SignInProblem.Offline => Strings.UnlockOffline,
        SignInProblem.NoEmail => Strings.UnlockNoEmail,
        SignInProblem.Blocked => Strings.UnlockBlocked,
        SignInProblem.ServerDown => Strings.UnlockServerDown,
        _ => Strings.UnlockSignInFailed,
    };

    private void Refuse(SignInProblem why)
    {
        Problem = why;
        Message = ProblemText;
        Did?.Invoke(Strings.DidUnlockRefused);
    }

    /// <summary>Opens GitHub's code page; the person chooses when, after seeing the code.</summary>
    public RelayCommand OpenGitHubCommand { get; }

    public RelayCommand CancelSignInCommand { get; }

    private void Waiting(DeviceSignIn? signIn)
    {
        waiting = signIn;
        OnPropertyChanged(nameof(UserCode));
        OnPropertyChanged(nameof(IsWaiting));
        OnPropertyChanged(nameof(IsStarting));
    }

    /// <summary>Opens a web page; set at start.</summary>
    public Action<Uri> OpenLink { get; set; } = _ => { };

    /// <summary>Signs in with GitHub: shows the code to type and unlocks with the code the server signs.</summary>
    public async Task SignInAsync()
    {
        if (!CanSignIn)
        {
            return;
        }
        CancelSignIn();
        Problem = null;
        var cancel = signingIn = new CancellationTokenSource();
        try
        {
            var signIn = await server!.StartAsync(cancel.Token);
            if (signIn == null)
            {
                Refuse(SignInProblem.Offline);
                return;
            }
            if (signingIn != cancel)
            {
                return;
            }
            Message = null;
            Waiting(signIn);
            var (grant, why) = await server.FinishAsync(signIn, cancel.Token);
            if (grant == null || entitlements.Unlock(grant.Email, grant.Code) != UnlockResult.Unlocked)
            {
                Refuse(grant == null ? why : SignInProblem.Failed);
                return;
            }
            entitlements.SignedIn();
            Message = ShownMessage();
            StateChanged();
            Did?.Invoke(Strings.DidUnlocked);
            Unlocked?.Invoke(this, EventArgs.Empty);
        }
        catch (OperationCanceledException)
        {
            // Signed in again, or unlocked or removed another way meanwhile.
        }
        finally
        {
            if (signingIn == cancel)
            {
                signingIn = null;
                Waiting(null);
            }
        }
    }

    /// <summary>At start, in the background: locks a code the maintainer has retired, and unlocks one no longer retired. Offline, the saved list holds.</summary>
    public async Task CheckRetiredAsync()
    {
        if (server != null && entitlements.ChecksRetired && await server.RetiredAsync(CancellationToken.None) is { } retired)
        {
            entitlements.Retire(retired);
            Message = ShownMessage();
            StateChanged();
        }
    }

    /// <summary>
    /// At start, in the background: unlocks Pro when the Store says the add-on is owned. Once owned it is saved and the
    /// Store is not asked again; any other answer changes nothing.
    /// </summary>
    public async Task CheckStoreAsync()
    {
        if (store != null && !entitlements.StorePro && await store.OwnedAsync() == true)
        {
            entitlements.StoreOwned();
            Message = ShownMessage();
            StateChanged();
            Unlocked?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Opens the Store's dialog for the add-on; once owned, Pro unlocks.</summary>
    public async Task GetStoreProAsync()
    {
        if (store == null || IsBuying)
        {
            return;
        }
        IsBuying = true;
        Message = null;
        bool? got;
        try
        {
            got = await store.GetAsync(Window());
        }
        finally
        {
            IsBuying = false;
        }
        if (got == true)
        {
            entitlements.StoreOwned();
        }
        Message = got switch
        {
            true => ShownMessage(),
            false => Strings.UnlockStoreCancelled,
            null => Strings.UnlockStoreFailed,
        };
        StateChanged();
        Did?.Invoke(got == true ? Strings.DidGotStorePro : Strings.DidStoreProNotGot);
        if (got == true)
        {
            Unlocked?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Raised when a valid pair unlocked, so the popup closes.</summary>
    public event EventHandler? Unlocked;

    public string Email
    {
        get => email;
        set => SetField(ref email, value);
    }

    public string Code
    {
        get => code;
        set => SetField(ref code, value);
    }

    /// <summary>True when unlocked by a personal code: the popup then offers Remove code.</summary>
    public bool IsUnlocked => entitlements.LicensedTo is not null;

    /// <summary>True when Pro was bought in the Microsoft Store: there is then nothing to enter or remove, the popup only says so.</summary>
    public bool StoreOwned => entitlements.StorePro;

    /// <summary>The email and code fields and Unlock: while locked, and never once Pro is owned from the Store.</summary>
    public bool ShowsCodeEntry => !IsUnlocked && !StoreOwned;

    /// <summary>True when the extra features are unlocked, by a code or by a free-unlock build: the status line shows <see cref="UnlockedText"/> instead of the top bar's Unlock button.</summary>
    public bool FeaturesUnlocked => entitlements.IsUnlocked(Feature.Pro);

    /// <summary>The status line's "Unlocked to &lt;name&gt;" (the email's name part) or "Unlocked (free beta)"; null while locked.</summary>
    public string? UnlockedText =>
        entitlements.LicensedTo is { } licensedTo ? string.Format(CultureInfo.CurrentCulture, Strings.UnlockedFor, LicenceName.From(licensedTo))
        : entitlements.StorePro ? Strings.UnlockedByStore
        : FeaturesUnlocked ? Strings.UnlockFreeBeta
        : null;

    // The Store app has no beta updates, so its popups do not promise them.
    public string ProText => store == null ? Strings.ProLockedText : Strings.ProLockedTextStore;

    public string ThanksText => store == null ? Strings.ProThanksText : Strings.ProThanksTextStore;

    /// <summary>The Store app gets Pro only from the Store, so it offers no key while locked.</summary>
    public bool ShowsKeyMenu => store == null || FeaturesUnlocked;

    /// <summary>The Help menu item (#688): "Unlock Pro with key..." while locked, "License..." once unlocked, so it never offers to unlock what is unlocked.</summary>
    public string MenuText => FeaturesUnlocked ? Strings.MenuLicense : Strings.MenuUnlock;

    /// <summary>Who it is unlocked for, why a code was refused, or that this build takes no codes.</summary>
    public string? Message
    {
        get => message;
        private set => SetField(ref message, value);
    }

    public RelayCommand UnlockCommand { get; }

    public RelayCommand RemoveCommand { get; }

    /// <summary>Called with each user action here, for the log and the aliveness strip (#714); set by the main view model. Never the code.</summary>
    public Action<string>? Did { get; set; }

    /// <summary>Empties the fields and forgets an earlier refusal; called each time the popup opens.</summary>
    public void Reset()
    {
        Email = "";
        Code = "";
        if (signingIn == null) // a waiting sign-in keeps its code to type in view
        {
            Message = ShownMessage();
        }
    }

    internal void CancelSignIn()
    {
        signingIn?.Cancel();
        signingIn = null;
        Waiting(null);
    }

    private void Unlock()
    {
        var result = entitlements.Unlock(Email, Code);
        if (result == UnlockResult.Unlocked)
        {
            CancelSignIn(); // or it would replace this code later
        }
        Message = result switch
        {
            UnlockResult.Unlocked => ShownMessage(),
            UnlockResult.NoMatch => Strings.UnlockNoMatch,
            _ => Strings.UnlockNotAvailable,
        };
        StateChanged();
        Did?.Invoke(result == UnlockResult.Unlocked ? Strings.DidUnlocked : Strings.DidUnlockRefused);
        if (result == UnlockResult.Unlocked)
        {
            Unlocked?.Invoke(this, EventArgs.Empty);
        }
    }

    private void Remove()
    {
        CancelSignIn();
        entitlements.Remove();
        Email = "";
        Code = "";
        Message = ShownMessage();
        StateChanged();
        Did?.Invoke(Strings.DidUnlockRemoved);
    }

    private void StateChanged()
    {
        OnPropertyChanged(nameof(IsUnlocked));
        OnPropertyChanged(nameof(StoreOwned));
        OnPropertyChanged(nameof(ShowsCodeEntry));
        OnPropertyChanged(nameof(FeaturesUnlocked));
        OnPropertyChanged(nameof(UnlockedText));
        OnPropertyChanged(nameof(MenuText));
        OnPropertyChanged(nameof(ShowsKeyMenu));
        OnPropertyChanged(nameof(CanGetStorePro));
        OnPropertyChanged(nameof(CanSignIn));
    }

    // The popup names the full email (the status line shows the name only).
    private string? ShownMessage() =>
        entitlements.LicensedTo is { } licensedTo ? string.Format(CultureInfo.CurrentCulture, Strings.UnlockedFor, licensedTo)
        : entitlements.StorePro ? Strings.UnlockedByStore
        : entitlements.FreeUnlock ? Strings.UnlockFreeBeta
        : store != null || entitlements.CodesAvailable ? null
        : Strings.UnlockNotAvailable;
}
