using System.Globalization;
using UsbHelper.App.Resources;

namespace UsbHelper.App.ViewModels;

/// <summary>What a report is about; each is evidence for a different change in the project.</summary>
public enum ReportKind
{
    NewMachine,
    WrongResult,
    Philosophy,
    Bug,
    Feature,
}

/// <summary>The report popup: the type of issue, a one-line title and the notes. The same popup serves "Report this machine" and "Submit bug or request".</summary>
public sealed class ReportOptions : ObservableObject
{
    private int kindIndex;
    private string title = "";
    private string notes = "";

    public ReportOptions(ReportKind kind, string title = "")
    {
        kindIndex = (int)kind;
        this.title = title;
    }

    /// <summary>The position in the type list, for the combo box.</summary>
    public int KindIndex
    {
        get => kindIndex;
        set
        {
            if (SetField(ref kindIndex, Math.Clamp(value, 0, Enum.GetValues<ReportKind>().Length - 1)))
            {
                OnPropertyChanged(nameof(NotesHint));
            }
        }
    }

    /// <summary>The notes box's hint: for a machine, what it does that the standard limits do not allow (a problem machine is the main reason to report one).</summary>
    public string NotesHint => Kind == ReportKind.NewMachine ? Strings.ReportNotesHintMachine : Strings.ReportNotesHint;

    /// <summary>What the saved file holds, and that it is encrypted when this build has the key.</summary>
    public string Includes => ReportKey.Value == null ? Strings.ReportIncludes : Strings.ReportIncludesEncrypted;

    public ReportKind Kind => (ReportKind)kindIndex;

    public string Title
    {
        get => title;
        set
        {
            if (SetField(ref title, value ?? ""))
            {
                OnPropertyChanged(nameof(CanSave));
            }
        }
    }

    public string Notes
    {
        get => notes;
        set => SetField(ref notes, value ?? "");
    }

    /// <summary>A title is needed: it becomes the issue's title.</summary>
    public bool CanSave => title.Trim().Length > 0;

    /// <summary>The report file's name, <c>usb-helper-report_YYYY-MM-DD_HH.mm.json</c>.</summary>
    public static string FileName(DateTime time) =>
        $"usb-helper-report_{time.ToString("yyyy-MM-dd_HH.mm", CultureInfo.InvariantCulture)}.json";

    /// <summary>The word the issue's title starts with, and the value of <c>type</c> in the report file.</summary>
    public static string Slug(ReportKind kind) => kind switch
    {
        ReportKind.NewMachine => "machine",
        ReportKind.WrongResult => "wrong-result",
        ReportKind.Philosophy => "philosophy",
        ReportKind.Bug => "bug",
        _ => "feature",
    };

    public static string Label(ReportKind kind) => kind switch
    {
        ReportKind.NewMachine => Strings.ReportKindMachine,
        ReportKind.WrongResult => Strings.ReportKindWrong,
        ReportKind.Philosophy => Strings.ReportKindPhilosophy,
        ReportKind.Bug => Strings.ReportKindBug,
        _ => Strings.ReportKindFeature,
    };
}
