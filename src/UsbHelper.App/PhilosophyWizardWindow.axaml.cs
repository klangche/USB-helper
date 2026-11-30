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
        Closing += (_, e) =>
        {
            if (!answered && !e.IsProgrammatic)
            {
                e.Cancel = true;
                Ask.IsVisible = true;
            }
        };
    }

    private bool answered;

    /// <summary>Keep the answers as the draft the wizard opens on next time; true unless "Discard" closed it.</summary>
    public bool KeepDraft { get; private set; } = true;

    private void CloseClick(object? sender, RoutedEventArgs e) => Ask.IsVisible = true;

    private void KeepClick(object? sender, RoutedEventArgs e) => Answer(keep: true);

    private void DiscardClick(object? sender, RoutedEventArgs e) => Answer(keep: false);

    private void Answer(bool keep)
    {
        (KeepDraft, answered) = (keep, true);
        Close();
    }
}
