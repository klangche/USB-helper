using System.Globalization;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using UsbHelper.App.Resources;
using UsbHelper.App.ViewModels;

namespace UsbHelper.App;

/// <summary>
/// The philosophy wizard (#402, #403): the window over <see cref="PhilosophyWizardViewModel"/>. Closing, by Close or the
/// window's X, asks first whether to keep the answers as a draft; only the answer closes it. A save closes it too.
/// </summary>
public partial class PhilosophyWizardWindow : InAppDialog
{
    private bool answered;

    public PhilosophyWizardWindow()
    {
        InitializeComponent();
        // Only the user's own close asks; the app shutting down (Cmd+Q, logoff) closes it and keeps the draft.
        Closing += (_, e) =>
        {
            if (!answered && !e.IsProgrammatic)
            {
                e.Cancel = true;
                Ask.IsVisible = true;
            }
        };
        DataContextChanged += (_, _) =>
        {
            if (DataContext is PhilosophyWizardViewModel wizard)
            {
                wizard.Saved += (_, _) => Answer(keep: false);
                wizard.ExportRequested += (_, export) => Export(wizard, export);
            }
        };
    }

    /// <summary>Keep the answers as the draft the wizard opens on next time; true unless "Discard" or a save closed it.</summary>
    public bool KeepDraft { get; private set; } = true;

    private void CloseClick(object? sender, RoutedEventArgs e) => Ask.IsVisible = true;

    private void KeepClick(object? sender, RoutedEventArgs e) => Answer(keep: true);

    private void DiscardClick(object? sender, RoutedEventArgs e) => Answer(keep: false);

    private void Answer(bool keep)
    {
        (KeepDraft, answered) = (keep, true);
        Close();
    }

    private void SendClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is PhilosophyWizardViewModel { SendUrl: { } url } wizard)
        {
            _ = TopLevel.GetTopLevel(this)?.Clipboard?.SetTextAsync(wizard.Yaml);
            _ = TopLevel.GetTopLevel(this)?.Launcher.LaunchUriAsync(url);
        }
    }

    private void CopyClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is PhilosophyWizardViewModel wizard)
        {
            _ = TopLevel.GetTopLevel(this)?.Clipboard?.SetTextAsync(wizard.Yaml);
        }
    }

    // Remove on a card: the item is taken out of whichever list of the wizard holds it.
    private void RemoveClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not PhilosophyWizardViewModel wizard || (sender as Control)?.DataContext is not { } item)
        {
            return;
        }
        _ = item switch
        {
            WizardSource source => wizard.Sources.Remove(source),
            WizardMeasure count => wizard.OwnCounts.Remove(count),
            WizardLimit limit => wizard.SpecialCases.Remove(limit),
            WizardCableNote note => wizard.CableNotes.Remove(note),
            WizardCableModel model => wizard.CableModels.Remove(model),
            _ => false,
        };
    }

    // Export (#403): a manufacturer philosophy is saved where the user picks, named <id>-<date>.yaml.
    private async void Export(PhilosophyWizardViewModel wizard, WizardExport export)
    {
        try
        {
            var file = await TopLevel.GetTopLevel(this)!.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = Strings.WizardExportTitle,
                SuggestedFileName = export.FileName,
                DefaultExtension = "yaml",
                FileTypeChoices = [new FilePickerFileType("YAML") { Patterns = ["*.yaml"] }],
            });
            if (file == null)
            {
                return;
            }
            await using var stream = await file.OpenWriteAsync();
            await using var writer = new StreamWriter(stream);
            await writer.WriteAsync(export.Yaml);
            wizard.Done(null, file.Name);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            wizard.Done(string.Format(CultureInfo.CurrentCulture, Strings.WizardNotExported, e.Message), export.FileName);
        }
    }
}
