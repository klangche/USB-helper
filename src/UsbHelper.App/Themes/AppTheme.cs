namespace UsbHelper.App.Themes;

/// <summary>
/// A look for the app (#756): a Styles file loaded after <c>DefaultTheme.axaml</c> that overrides its colour names (each for
/// light and dark) and may add control styles. Company themes are added here later, from their own files.
/// </summary>
/// <param name="Create">Makes the theme's Styles; null for the default look, which is DefaultTheme.axaml alone.</param>
/// <param name="Restricted">Offered only to the licence that tests designs (<see cref="Licensing.DesignTester"/>).</param>
public sealed record AppTheme(string Id, string Name, Func<Avalonia.Styling.IStyle>? Create, bool Restricted)
{
    public const string DefaultId = "v1";

    /// <summary>The classic design (V1): no longer offered (owner 2026-12-25); its code stays for now.</summary>
    public static AppTheme Default { get; } = new(DefaultId, "V1", null, false);

    /// <summary>The new design (side track): a separate shell (<see cref="DesignShell"/>) over the same view model, in the default colours.</summary>
    public const string DesignId = "design";

    public static AppTheme Design { get; } = new(DesignId, "V2", null, false);

    public static IReadOnlyList<AppTheme> All { get; } = [Design];

    /// <summary>The themes <paramref name="allowRestricted"/> may choose from, the default first.</summary>
    public static IReadOnlyList<AppTheme> Offered(bool allowRestricted) => [.. All.Where(theme => allowRestricted || !theme.Restricted)];

    /// <summary>The saved theme, or V2 for an unknown id (older settings files say "default" or "v1"), so everyone gets V2.</summary>
    public static AppTheme Resolve(string? id, bool allowRestricted) => Offered(allowRestricted).FirstOrDefault(theme => theme.Id == id) ?? Design;
}
