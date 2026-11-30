namespace UsbHelper.App.Settings;

/// <summary>
/// custom.yaml next to settings.json (#300): the user's own guide as they wrote it. Without a path (a model without a
/// settings file) the text is kept in memory only.
/// </summary>
public sealed class CustomGuideFile(string? path)
{
    private string? text;

    /// <summary>Where the file is kept; null when it is kept in memory only.</summary>
    public string? Path { get; } = path;

    /// <summary>The saved text, or null when there is none.</summary>
    /// <exception cref="IOException">The file could not be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The file is not readable.</exception>
    public string? Read() => Path == null ? text : File.Exists(Path) ? File.ReadAllText(Path) : null;

    /// <summary>
    /// The v4 Custom files next to it (#401), <c>custom-&lt;YYYY-MM-DD&gt;.yaml</c>, by file name; empty in memory only
    /// or when there are none. The v3 <c>custom.yaml</c> is never among them, and never changed by them.
    /// </summary>
    /// <exception cref="IOException">A file could not be read.</exception>
    /// <exception cref="UnauthorizedAccessException">A file is not readable.</exception>
    public IReadOnlyDictionary<string, string> ReadVersions() =>
        Path == null || System.IO.Path.GetDirectoryName(Path) is not { } folder ? new Dictionary<string, string>(versions)
            : !Directory.Exists(folder) ? new Dictionary<string, string>()
            : Directory.EnumerateFiles(folder, "custom-*.yaml").Select(file => System.IO.Path.GetFileName(file))
                .Where(Core.Database.CustomGuide.IsVersionFile).ToDictionary(name => name, name => File.ReadAllText(System.IO.Path.Combine(folder, name)));

    /// <summary>
    /// Writes a v4 Custom version (#403), <c>custom-&lt;YYYY-MM-DD&gt;.yaml</c>, next to <c>custom.yaml</c>, which it never
    /// changes; written next to it first, so a failed write keeps the old file. In memory only without a path.
    /// </summary>
    /// <exception cref="IOException">The file could not be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The folder or file is not writable.</exception>
    public void SaveVersion(string fileName, string yaml)
    {
        if (!Core.Database.CustomGuide.IsVersionFile(fileName))
        {
            throw new ArgumentException($"Not a Custom version file name: {fileName}", nameof(fileName));
        }
        if (Path == null || System.IO.Path.GetDirectoryName(Path) is not { } folder)
        {
            versions[fileName] = yaml;
            return;
        }
        Directory.CreateDirectory(folder);
        var target = System.IO.Path.Combine(folder, fileName);
        File.WriteAllText(target + ".tmp", yaml);
        File.Move(target + ".tmp", target, overwrite: true);
    }

    private readonly Dictionary<string, string> versions = [];

    /// <summary>Writes the text, creating the folder; written next to the file first, so a failed write keeps the old file.</summary>
    /// <exception cref="IOException">The file could not be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The folder or file is not writable.</exception>
    public void Save(string yaml)
    {
        if (Path == null)
        {
            text = yaml;
            return;
        }
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
        var temporary = Path + ".tmp";
        File.WriteAllText(temporary, yaml);
        File.Move(temporary, Path, overwrite: true);
    }
}
