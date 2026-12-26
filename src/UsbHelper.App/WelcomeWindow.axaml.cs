using Avalonia.Interactivity;

namespace UsbHelper.App;

/// <summary>
/// The welcome popup: how the app is used. Shown at the first start and from Settings. The result is one of the
/// <see cref="Settings.AppSettings.Usage"/> values, <see cref="Own"/>, or null when closed without a choice.
/// </summary>
public partial class WelcomeWindow : InAppDialog
{
    /// <summary>The third card: the user's own setup stays.</summary>
    internal const string Own = "Own";

    public WelcomeWindow()
        : this(null)
    {
    }

    /// <param name="ownSetup">What is ticked when it is neither starting point; the third card shows it, as the chosen one.</param>
    public WelcomeWindow(string? ownSetup)
    {
        InitializeComponent();
        if (ownSetup != null)
        {
            Width = 780; // Room for the third card.
            Cards.Columns = 3;
            OwnButton.IsVisible = true;
            OwnText.Text = ownSetup;
        }
    }

    private void PersonalClick(object? sender, RoutedEventArgs e) => Close(Settings.AppSettings.PersonalUsage);

    private void ProAvClick(object? sender, RoutedEventArgs e) => Close(Settings.AppSettings.ProAvUsage);

    // The user's own setup is what is already there: nothing changes.
    private void OwnClick(object? sender, RoutedEventArgs e) => Close(Own);
}
