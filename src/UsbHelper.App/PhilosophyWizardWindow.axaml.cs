using Avalonia.Controls;
using Avalonia.Interactivity;

namespace UsbHelper.App;

/// <summary>
/// The philosophy wizard (#402): the window over <see cref="ViewModels.PhilosophyWizardViewModel"/>. Closing keeps the
/// answers as a draft unless "Discard" is chosen.
/// </summary>
public partial class PhilosophyWizardWindow : Window
{
    public PhilosophyWizardWindow()
    {
        InitializeComponent();
    }

    /// <summary>Keep the answers as the draft the wizard opens on next time; true unless "Discard" closed it.</summary>
    public bool KeepDraft { get; private set; } = true;

    private void KeepClick(object? sender, RoutedEventArgs e)
    {
        KeepDraft = true;
        Close();
    }

    private void DiscardClick(object? sender, RoutedEventArgs e)
    {
        KeepDraft = false;
        Close();
    }
}
