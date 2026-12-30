using System.Collections.ObjectModel;
using System.Globalization;
using UsbHelper.App.Resources;
using UsbHelper.Core.Diagnostics;

namespace UsbHelper.App.ViewModels;

/// <summary>The log window: every logged event of this session, newest at the bottom, and its export.</summary>
public sealed class LogViewModel : ObservableObject
{
    private readonly EventLog log;

    /// <summary>Follows <paramref name="log"/>; entries must be added on the UI thread.</summary>
    public LogViewModel(EventLog log)
    {
        this.log = log;
        Lines = [.. log.Entries.SelectMany(entry => page.Add(entry.ToString()))];
        log.Added += entry => Append(entry.ToString());
        log.Cleared += () =>
        {
            page.Clear();
            Lines.Clear();
        };
    }

    private readonly LogPage page = new();

    /// <summary>The page's lines (see <see cref="LogPage"/>); <see cref="Export"/> has the log as written.</summary>
    public ObservableCollection<string> Lines { get; }

    private void Append(string entry)
    {
        foreach (var line in page.Add(entry))
        {
            Lines.Add(line);
        }
    }

    /// <summary>Called with each user action here, for the log and the aliveness strip (#714); set by the main view model.</summary>
    public Action<string>? Did { get; set; }

    /// <summary>Empties the log, as a refresh that clears it does; the entries are logged again as they happen.</summary>
    public void Clear()
    {
        if (!CanClear)
        {
            return;
        }
        log.Clear();
        ClearedByUser?.Invoke();
    }

    /// <summary>The Clear button was pressed; the app's own clearing does not raise it.</summary>
    public event Action? ClearedByUser;

    /// <summary>The log was written to a file: from the menu, the log window or the session popup alike (#714).</summary>
    public void Saved() => Did?.Invoke(Strings.DidSavedLog);

    public string ExportFileName => $"usb-helper-log-{DateTime.Now.ToString("yyyy-MM-dd-HHmmss", CultureInfo.InvariantCulture)}.txt";

    /// <summary>The whole log as plain text, unknown findings included.</summary>
    public string Export() => Clean(shown ?? log.Export());

    /// <summary>Takes personal data out of the saved log; the main view model adds what only it knows.</summary>
    public Func<string, string> Clean { get; set; } = text => PersonalData.AppleNames(PersonalData.Log(text, []), new Dictionary<string, int>());

    // A report file's log, while one is open: shown and saved in place of this computer's.
    private string? shown;

    /// <summary>False while an opened file's log is shown: it cannot be cleared, so the button is hidden.</summary>
    public bool CanClear => shown == null;

    /// <summary>Shows <paramref name="fileLog"/> (an opened file's log text) in place of this computer's log; null brings this computer's back.</summary>
    public void Show(string? fileLog)
    {
        shown = fileLog;
        OnPropertyChanged(nameof(CanClear));
        page.Clear();
        Lines.Clear();
        foreach (var entry in fileLog == null ? log.Entries.Select(entry => entry.ToString()) : fileLog.Split('\n'))
        {
            Append(entry);
        }
    }
}
