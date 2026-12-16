using System.Collections.ObjectModel;
using System.Globalization;
using UsbHelper.App.Resources;
using UsbHelper.Core.Diagnostics;

namespace UsbHelper.App.ViewModels;

/// <summary>The log window: every logged event of this session, newest at the bottom, and its export.</summary>
public sealed class LogViewModel
{
    private readonly EventLog log;

    /// <summary>Follows <paramref name="log"/>; entries must be added on the UI thread.</summary>
    public LogViewModel(EventLog log)
    {
        this.log = log;
        Lines = [.. log.Entries.Select(entry => entry.ToString())];
        log.Added += entry => Lines.Add(entry.ToString());
        log.Cleared += Lines.Clear;
    }

    public ObservableCollection<string> Lines { get; }

    /// <summary>Called with each user action here, for the log and the aliveness strip (#714); set by the main view model.</summary>
    public Action<string>? Did { get; set; }

    /// <summary>Empties the log, as a refresh that clears it does; the entries are logged again as they happen.</summary>
    public void Clear() => log.Clear();

    /// <summary>The log was written to a file: from the menu, the log window or the session popup alike (#714).</summary>
    public void Saved() => Did?.Invoke(Strings.DidSavedLog);

    public string ExportFileName => $"usb-helper-log-{DateTime.Now.ToString("yyyy-MM-dd-HHmmss", CultureInfo.InvariantCulture)}.txt";

    /// <summary>The whole log as plain text, unknown findings included.</summary>
    public string Export() => log.Export();
}
