using System.Globalization;
using UsbHelper.App.Resources;

namespace UsbHelper.App.ViewModels;

/// <summary>The parts the export popup can include.</summary>
[Flags]
public enum ExportParts
{
    None = 0,
    Setup = 1,
    Tree = 2,
    Screenshot = 4,
    Log = 8,
    Pdf = 16,
    /// <summary>The USB standards page as a PDF.</summary>
    Standards = 32,
    All = Setup | Tree | Screenshot | Log | Pdf | Standards,
}

/// <summary>What the export popup was closed with: save the ticked parts, or open the one ticked part.</summary>
public enum ExportAction
{
    Save,
    Open,
}

/// <summary>
/// The export popup: the optional room or system name and the ticked parts. The PDF is ticked at first when it can be made,; one part is saved as that file alone, several as a zip.
/// </summary>
public sealed class ExportOptions : ObservableObject
{
    private readonly MainViewModel main;
    private ExportParts parts;

    public ExportOptions(MainViewModel main)
    {
        this.main = main;
        parts = (PdfAvailable ? ExportParts.Pdf : ExportParts.None);
        main.PropertyChanged += PdfTipChanged;
    }

    /// <summary>Stops following the main window; call when the popup closes.</summary>
    public void Close() => main.PropertyChanged -= PdfTipChanged;

    // The licence or the tree can change while the popup is open: the PDF box and its tooltip follow.
    private void PdfTipChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MainViewModel.PdfTip))
        {
            return;
        }
        OnPropertyChanged(nameof(PdfAvailable));
        OnPropertyChanged(nameof(PdfTip));
        OnPropertyChanged(nameof(PdfLabel));
        if (!PdfAvailable)
        {
            IncludePdf = false;
        }
        else if (parts == ExportParts.None)
        {
            IncludePdf = true; // Unlocked while the Export tab is open.
        }
    }

    /// <summary>The room or system name (#186), shared with the main window for the tree text and the report.</summary>
    public string Name
    {
        get => main.RoomName;
        set
        {
            main.RoomName = value;
            Changed();
        }
    }

    public bool PdfAvailable => main.PdfTip == null;

    /// <summary>Why the PDF cannot be ticked, for its tooltip; null when it can.</summary>
    public string? PdfTip => main.PdfTip;

    /// <summary>The PDF box's label: "Unlock for PDF report" while locked, so the greyed box says why.</summary>
    public string PdfLabel => main.PdfTip == Strings.ExportPdfLocked ? Strings.ExportPdfUnlock : Strings.ExportPartPdf;

    public bool IncludePdf { get => Has(ExportParts.Pdf); set => Set(ExportParts.Pdf, value); }

    public bool IncludeStandards { get => Has(ExportParts.Standards); set => Set(ExportParts.Standards, value); }

    public bool IncludeLog { get => Has(ExportParts.Log); set => Set(ExportParts.Log, value); }

    /// <summary>The full data part's name and tip: they say the file is encrypted when this build has the key.</summary>
    public string SetupLabel => ReportKey.Value == null ? Strings.ExportPartSetup : Strings.ExportPartSetupEncrypted;

    public string? SetupTip => ReportKey.Value == null ? null : Strings.ExportEncryptedNote;

    public bool IncludeSetup { get => Has(ExportParts.Setup); set => Set(ExportParts.Setup, value); }

    public bool IncludeTree { get => Has(ExportParts.Tree); set => Set(ExportParts.Tree, value); }

    public bool IncludeScreenshot { get => Has(ExportParts.Screenshot); set => Set(ExportParts.Screenshot, value); }

    public ExportParts Parts => parts;

    /// <summary>Why Save is disabled; null when it is enabled. A name is optional, also for the PDF: the file then has the date and time.</summary>
    public string? Hint => parts == ExportParts.None ? Strings.ExportNothingTicked : null;

    /// <summary>"Export all": every part ticked, the PDF too when it can be made.</summary>
    public void TickAll()
    {
        foreach (var part in new[] { ExportParts.Pdf, ExportParts.Log, ExportParts.Setup, ExportParts.Tree, ExportParts.Screenshot, ExportParts.Standards })
        {
            Set(part, true, part switch
            {
                ExportParts.Pdf => nameof(IncludePdf),
                ExportParts.Log => nameof(IncludeLog),
                ExportParts.Setup => nameof(IncludeSetup),
                ExportParts.Tree => nameof(IncludeTree),
                ExportParts.Standards => nameof(IncludeStandards),
                _ => nameof(IncludeScreenshot),
            });
        }
    }

    public bool CanSave => Hint == null;

    /// <summary>Open is shown when exactly one part is ticked and it can be saved: that one file opens in its app.</summary>
    public bool CanOpen => CanSave && System.Numerics.BitOperations.PopCount((uint)parts) == 1;

    /// <summary>The file name the save dialog will suggest.</summary>
    public string FileName => string.Format(CultureInfo.CurrentCulture, Strings.ExportFileName, main.SaveFileName(parts, DateTime.Now));

    private bool Has(ExportParts part) => parts.HasFlag(part);

    private void Set(ExportParts part, bool on, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        var next = on && (part != ExportParts.Pdf || PdfAvailable) ? parts | part : parts & ~part;
        if (next != parts)
        {
            parts = next;
            OnPropertyChanged(name);
            OnPropertyChanged(nameof(Parts));
            Changed();
        }
    }

    private void Changed()
    {
        OnPropertyChanged(nameof(Hint));
        OnPropertyChanged(nameof(CanSave));
        OnPropertyChanged(nameof(CanOpen));
        OnPropertyChanged(nameof(FileName));
    }
}
