using Avalonia.Interactivity;

namespace UsbHelper.App;

/// <summary>
/// The welcome popup: how the app is used. Shown at the first start and from Settings. The result is one of the
/// <see cref="Settings.AppSettings.Usage"/> values, or null when closed without a choice.
/// </summary>
public partial class WelcomeWindow : InAppDialog
{
    public WelcomeWindow()
        : this(null, false)
    {
    }

    /// <param name="ownSetup">What is ticked when it is neither starting point; the third card shows it, as the chosen one.</param>
    /// <param name="onlyThisComputer">This computer is all that is chosen: its button is drawn switched on.</param>
    public WelcomeWindow(string? ownSetup, bool onlyThisComputer)
    {
        InitializeComponent();
        PersonalPreview.Classes.Set("on", onlyThisComputer);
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
    private void OwnClick(object? sender, RoutedEventArgs e) => Close();
}
