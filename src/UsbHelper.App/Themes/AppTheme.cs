namespace UsbHelper.App.Themes;

/// <summary>
/// A look for the app (#756): a Styles file loaded after <c>DefaultTheme.axaml</c> that overrides its colour names (each for
/// light and dark) and may add control styles. Company themes are added here later, from their own files.
/// </summary>
/// <param name="Create">Makes the theme's Styles; null for the default look, which is DefaultTheme.axaml alone.</param>
/// <param name="Restricted">Offered only to the licence that tests designs (<see cref="Licensing.DesignTester"/>).</param>
public sealed record AppTheme(string Id, string Name, Func<Avalonia.Styling.IStyle>? Create, bool Restricted, ThemeLayout? LayoutOverride = null)
{
    /// <summary>Where the main window's areas sit (#776); the default layout unless the theme moves them.</summary>
    public ThemeLayout Layout => LayoutOverride ?? ThemeLayout.Default;

    public const string DefaultId = "default";

    public static AppTheme Default { get; } = new(DefaultId, "Default", null, false);

    public static AppTheme Apple { get; } = new("apple", "Apple (test)", () => new AppleTheme(), true);

    public static IReadOnlyList<AppTheme> All { get; } = [Default, Apple];

    /// <summary>The themes <paramref name="allowRestricted"/> may choose from, the default first.</summary>
    public static IReadOnlyList<AppTheme> Offered(bool allowRestricted) => [.. All.Where(theme => allowRestricted || !theme.Restricted)];

    /// <summary>The saved theme, or the default for an unknown id or a restricted one that is not allowed.</summary>
    public static AppTheme Resolve(string? id, bool allowRestricted) => Offered(allowRestricted).FirstOrDefault(theme => theme.Id == id) ?? Default;
}
