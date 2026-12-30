namespace UsbHelper.App.ViewModels;

/// <summary>What the main window's commands need from the view: file pickers, windows and closing the app.</summary>
public interface IMainWindowActions
{
    /// <summary>Asks where to save the log, then writes it.</summary>
    void ExportLog();

    void ShowSettings();

    /// <summary>Opens Settings, in V2 at the Pro section; a locked feature leads here.</summary>
    void ShowPro() => ShowSettings();

    /// <summary>Opens the unlock popup (#238).</summary>
    void ShowUnlock();

    void ShowAbout();

    /// <summary>
    /// Opens the Custom editor (#300) with <paramref name="editor"/>; calls <see cref="MainViewModel.CustomGuideClosed"/>
    /// when it closes.
    /// </summary>
    void ShowCustomGuide(CustomGuideViewModel editor);

    /// <summary>
    /// Opens the philosophy wizard (#402) on <paramref name="wizard"/>; calls <see cref="MainViewModel.PhilosophyWizardClosed"/>
    /// with whether to keep a draft when it closes. Nothing by default, for views without it.
    /// </summary>
    void ShowPhilosophyWizard(PhilosophyWizardViewModel wizard)
    {
    }

    void Exit();

    /// <summary>
    /// Takes a screenshot of the window, opens the export popup (name and parts), asks where to save, then writes it.
    /// </summary>
    void ExportSetup();

    /// <summary>Opens the Tests window (#715). Nothing by default, for views without it.</summary>
    void ShowTests()
    {
    }

    /// <summary>Opens the log window. Nothing by default, for views without it.</summary>
    void ShowLog()
    {
    }

    /// <summary>
    /// Asks whether to refresh only, or refresh and clear the log (#206), then calls
    /// <see cref="MainViewModel.RequestRefresh"/>; nothing on cancel.
    /// </summary>
    void ConfirmRefresh();

    /// <summary>File > Open file...: asks for a report JSON and shows it (view mode). Nothing by default, for views without it.</summary>
    void OpenFile()
    {
    }

    /// <summary>Closes the open file and shows this computer again. Nothing by default, for views without it.</summary>
    void CloseFile()
    {
    }

    /// <summary>Puts <paramref name="text"/> on the clipboard.</summary>
    void CopyText(string text);

    /// <summary>Opens <paramref name="url"/> in the browser (#487). Nothing by default, for views without it.</summary>
    void OpenLink(Uri url)
    {
    }

    /// <summary>Opens the report popup (type, title, notes), saves the report file and opens the GitHub form. Nothing by default, for views without it.</summary>
    void ShowReport(ReportKind kind)
    {
    }
}
