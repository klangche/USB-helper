using UsbHelper.Core.Topology;

namespace UsbHelper.Core.Database;

/// <summary>
/// The hardware database: <c>base.yaml</c> (facts from the USB specification), <c>platforms/*.yaml</c> (one operating
/// system each, with its chips), <c>guides/*.yaml</c> (limits and recommendations, one file per guide) and <c>computers/**/*.yaml</c>
/// (problem machines, each on one platform and chip). Files whose name starts with a dot, such as
/// <c>.template.yaml</c>, are not loaded. Files are only read.
/// The files come from a folder (the repository's <c>database/</c>) or from resources built into the app (#102).
/// </summary>
public sealed class HardwareDatabase
{
    private const string BaseFile = "base.yaml";

    /// <summary>The database format this code reads: <c>schema_version</c> in base.yaml, and the <c>v3/</c> folder on the database branch (#288).</summary>
    public const int SchemaVersion = 3;

    // Kept for guides read later, such as custom.yaml (#300): they are checked against the same platforms, chips and tiers.
    private readonly IReadOnlyDictionary<string, List<string>> chips;
    private readonly long? maxTiers;

    // base.yaml's usb section, for a v4 guide read later (#401: the user's Custom); set once, when the database is made.
    private readonly ProfileValue? usb;

    private HardwareDatabase(
        Dictionary<string, ResolvedProfile> platforms, Dictionary<string, ResolvedProfile> computers, Dictionary<string, Guide> guides,
        IReadOnlyDictionary<string, List<string>> chips, long? maxTiers, int format, ProfileValue? usb = null)
    {
        this.usb = usb;
        Format = format;
        Platforms = platforms;
        Computers = computers;
        Guides = guides;
        this.chips = chips;
        this.maxTiers = maxTiers;
    }

    /// <summary>The format the files were read in: 3, or 4 (#327).</summary>
    public int Format { get; }

    /// <summary>One profile per operating system and chip, by id (platform and chip, for example <c>windows-intel</c>).</summary>
    public IReadOnlyDictionary<string, ResolvedProfile> Platforms { get; }

    public IReadOnlyDictionary<string, ResolvedProfile> Computers { get; }

    /// <summary>Every guide, selectable or not, by id (the file name).</summary>
    public IReadOnlyDictionary<string, Guide> Guides { get; }

    /// <summary>What a camera's or an audio format's level is called (base.yaml's <c>quality</c>); empty before format 6.</summary>
    public QualityLevels Quality { get; private init; } = QualityLevels.None;

    /// <summary>
    /// base.yaml's standard counts (#386), each with the path elements it adds: what a philosophy in the readable layout
    /// may name under <c>counts</c>. Empty in format 3.
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> StandardCounts { get; private init; } = new Dictionary<string, IReadOnlyList<string>>();

    /// <summary>
    /// The hidden hardware base (#660) for the log: base.yaml's USB-IF limits, then one line per source. Not a philosophy:
    /// it judges every system whatever philosophy is picked. Empty in format 3.
    /// </summary>
    public IReadOnlyList<string> BaseLines
    {
        get
        {
            if (Format < 4 || usb == null)
            {
                return [];
            }
            var limits = new[] { "usb.max_tiers", "usb.max_devices_per_controller", "usb4.max_router_depth" }
                .Select(key => usb.Find(key)?.Scalar is { } value ? $"{key} {value}" : null)
                .OfType<string>();
            return [$"USB-IF base ({BaseFile}, not a philosophy): {string.Join(", ", limits)}",
                .. (usb.Find("sources")?.Items ?? []).Select(source => $"USB-IF base source: {source.Scalar}")];
        }
    }

    /// <summary>USB-Helper's guide (<see cref="Guide.DefaultId"/>): ticked at start, and the fallback of every other guide.</summary>
    public Guide DefaultGuide => Guides[Guide.DefaultId];

    /// <summary>Loads and validates the database in <paramref name="folder"/>.</summary>
    /// <exception cref="DatabaseException">The database has one or more problems; all are listed.</exception>
    public static HardwareDatabase Load(string folder) =>
        Load(Directory.Exists(folder)
            // .yml too, so a file with that ending is reported, not silently left out.
            ? Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
                .Where(path => Path.GetExtension(path) is ".yaml" or ".yml")
                .ToDictionary(path => Path.GetRelativePath(folder, path).Replace('\\', '/'), File.ReadAllText)
            : []);

    /// <summary>Loads and validates the database from its files' contents.</summary>
    /// <param name="files">Each YAML file's content, by its path relative to the database folder, with '/' between folders.</param>
    /// <exception cref="DatabaseException">The database has one or more problems; all are listed.</exception>
    public static HardwareDatabase Load(IReadOnlyDictionary<string, string> files) => Load(files, SchemaVersion);

    /// <summary>
    /// Loads and validates a v4 database (#327): path elements and device kinds in base.yaml, <c>computer_hubs</c> in
    /// platform and computer files, and guides with measures and quoted rules.
    /// </summary>
    /// <exception cref="DatabaseException">The database has one or more problems; all are listed.</exception>
    public static HardwareDatabase LoadV4(IReadOnlyDictionary<string, string> files) => Load(files, 4);

    /// <summary>
    /// Loads and validates a v5 database (#516): read as v4, with Linux in place of Ubuntu and Debian and no Android or
    /// iPhone/iPad. A new folder, so apps that read only v4 keep getting v4 updates.
    /// </summary>
    /// <exception cref="DatabaseException">The database has one or more problems; all are listed.</exception>
    public static HardwareDatabase LoadV5(IReadOnlyDictionary<string, string> files) => Load(files, 5);

    /// <summary>
    /// Loads and validates a v6 database: read as v5, with <c>displays.max_external</c> in the platform files, for the
    /// operating system and per chip. A new folder, because a v5 app refuses a field it does not know.
    /// </summary>
    /// <exception cref="DatabaseException">The database has one or more problems; all are listed.</exception>
    public static HardwareDatabase LoadV6(IReadOnlyDictionary<string, string> files) => Load(files, 6);

    /// <summary>
    /// The minor version of format 6 this app knows (<c>schema_minor</c> in base.yaml, 0 when absent). A file of a newer
    /// minor only adds fields: this app ignores those it does not know in base, platform and computer files, so an
    /// addition needs no new folder.
    /// </summary>
    public const int KnownMinor = 1;

    private static int Minor(IReadOnlyDictionary<string, string> files) =>
        files.TryGetValue(BaseFile, out var yaml)
        && System.Text.RegularExpressions.Regex.Match(yaml, @"^schema_minor:\s*(\d+)", System.Text.RegularExpressions.RegexOptions.Multiline) is { Success: true } match
            ? int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : 0;

    private static HardwareDatabase Load(IReadOnlyDictionary<string, string> files, int format)
    {
        var errors = new List<DatabaseError>();
        var newerMinor = format >= 6 && Minor(files) > KnownMinor;
        var usb = ReadBase(files, format, errors, out var quality, newerMinor);
        var chips = new Dictionary<string, List<string>>();
        var platforms = ReadPlatforms(files, usb, format, chips, errors, newerMinor);
        var computers = ReadComputers(files, platforms, format, errors, newerMinor);
        var guides = ReadGuides(files, usb, format, chips, errors);
        foreach (var file in files.Keys.Where(file => !IsRead(file)).Order(StringComparer.Ordinal))
        {
            errors.Add(new DatabaseError(file, 0,
                "This file is not read: only base.yaml, platforms/*.yaml, guides/*.yaml and the .yaml files below computers/ are."));
        }

        if (errors.Count > 0)
        {
            throw new DatabaseException(errors);
        }
        return new HardwareDatabase(platforms, computers, guides, chips, MaxTiers(usb), format, usb)
        {
            Quality = quality,
            StandardCounts = format >= 4 ? GuideLayout.Standard(usb?.Find("counts")) : [],
        };
    }

    /// <summary>
    /// Reads one more guide that is not part of the database, such as the user's <c>custom.yaml</c> (#300): validated as
    /// every guide in <c>guides/</c>, with USB-Helper's guide as its fallback.
    /// </summary>
    /// <param name="file">The name used in errors and as the guide's file, for example <c>custom.yaml</c>.</param>
    /// <exception cref="DatabaseException">The guide has one or more problems; all are listed.</exception>
    internal Guide ReadGuide(string yaml, string file, string id, Action<ProfileValue, List<DatabaseError>>? check = null)
    {
        var errors = new List<DatabaseError>();
        var guide = ReadGuide(yaml, file, id, chips, maxTiers, DefaultGuide, errors, check);
        if (errors.Count > 0 || guide == null)
        {
            throw new DatabaseException(errors);
        }
        return guide;
    }

    // chips: every platform file's chip keys, also of a file with errors, for the guides' shape.
    private static Dictionary<string, ResolvedProfile> ReadPlatforms(
        IReadOnlyDictionary<string, string> files, ProfileValue usb, int format, Dictionary<string, List<string>> chips, List<DatabaseError> errors, bool newerMinor = false)
    {
        var hubsField = format >= 4 ? "computer_hubs" : "built_in_hub_levels";
        var platforms = new Dictionary<string, ResolvedProfile>();
        foreach (var file in FilesIn(files, "platforms", subfolders: false))
        {
            var root = ProfileFileReader.Read(files[file], file, errors);
            if (root == null)
            {
                continue;
            }
            ProfileSchema.Validate(root, format >= 6 ? ProfileSchema.PlatformFieldsV6 : format >= 4 ? ProfileSchema.PlatformFieldsV4 : ProfileSchema.PlatformFields, errors, newerMinor);
            var name = RequiredText(root, "name", errors);
            var chipList = root.Fields.GetValueOrDefault("chips");
            if (chipList is not { Kind: ValueKind.Mapping, Fields.Count: > 0 })
            {
                errors.Add(new DatabaseError(file, chipList?.Line ?? root.Line, $"Field 'chips' is required: at least one chip, each with 'name' and '{hubsField}'."));
                continue;
            }
            var platform = FileId(file);
            chips[platform] = [.. chipList.Fields.Keys];
            var body = Without(root, "name", "chips");
            var statuses = new Dictionary<string, string?> { [BaseFile] = Status(usb), [file] = Status(body) };
            var platformRoot = ProfileMerger.Merge(usb, body);
            foreach (var (key, chip) in chipList.Fields.Where(chip => chip.Value.Kind == ValueKind.Mapping))
            {
                var chipName = RequiredText(chip, "name", errors, $"chips.{key}.");
                if (chip.Find(hubsField) == null)
                {
                    errors.Add(new DatabaseError(file, chip.Line, $"Chip '{key}' must set '{hubsField}' (null when unknown)."));
                }
                if (name == null || chipName == null)
                {
                    continue;
                }
                var id = $"{platform}-{key}";
                var profile = new ResolvedProfile(id, [BaseFile, file], ProfileMerger.Merge(platformRoot, Without(chip, "name")), statuses)
                {
                    Platform = platform,
                    PlatformName = name,
                    Chip = key,
                    ChipName = chipName,
                };
                if (!platforms.TryAdd(id, profile))
                {
                    errors.Add(new DatabaseError(file, chip.Line, $"Duplicate id '{id}', already used in {platforms[id].Files[^1]}."));
                }
            }
        }
        return platforms;
    }

    private static Dictionary<string, ResolvedProfile> ReadComputers(
        IReadOnlyDictionary<string, string> files, Dictionary<string, ResolvedProfile> platforms, int format, List<DatabaseError> errors, bool newerMinor = false)
    {
        var computers = new Dictionary<string, ResolvedProfile>();
        foreach (var file in FilesIn(files, "computers", subfolders: true))
        {
            var root = ProfileFileReader.Read(files[file], file, errors);
            if (root == null)
            {
                continue;
            }
            var (id, idLine) = ComputedId(root, errors);
            ProfileSchema.Validate(Without(root, "id"), format >= 4 ? ProfileSchema.ComputerFieldsV4 : ProfileSchema.ComputerFields, errors, newerMinor);
            foreach (var field in new[] { "manufacturer", "model" })
            {
                if (root.Find(field) == null)
                {
                    errors.Add(new DatabaseError(file, root.Line, $"Computer profiles must set '{field}' explicitly."));
                }
            }
            var platform = RequiredText(root, "platform", errors);
            var chip = RequiredText(root, "chip_family", errors);
            if (id == null || platform == null || chip == null)
            {
                continue;
            }
            if (computers.TryGetValue(id, out var other))
            {
                errors.Add(new DatabaseError(file, idLine, $"Duplicate id '{id}' (computed from manufacturer and model), already used in {other.Files[^1]}."));
                continue;
            }
            var parent = platforms.Values.FirstOrDefault(profile => profile.Platform == platform && profile.Chip == chip);
            if (parent == null)
            {
                var known = platforms.Values.Any(profile => profile.Platform == platform);
                errors.Add(known
                    ? new DatabaseError(file, root.Fields["chip_family"].Line, $"Platform '{platform}' has no chip '{chip}'.")
                    : new DatabaseError(file, root.Fields["platform"].Line, $"Platform '{platform}' does not exist (platforms/{platform}.yaml)."));
                continue;
            }
            var body = Without(root, "platform", "chip_family");
            var statuses = parent.Files.ToDictionary(path => path, parent.StatusOf);
            statuses[file] = Status(body);
            computers.Add(id, new ResolvedProfile(id, [.. parent.Files, file], ProfileMerger.Merge(parent.Root, body), statuses)
            {
                Platform = parent.Platform,
                PlatformName = parent.PlatformName,
                Chip = parent.Chip,
                ChipName = parent.ChipName,
            });
        }
        return computers;
    }

    // Each guide is one file (guides/<id>.yaml). USB-Helper's is read first: it is the fallback of every other.
    private static Dictionary<string, Guide> ReadGuides(
        IReadOnlyDictionary<string, string> files, ProfileValue usb, int format, IReadOnlyDictionary<string, List<string>> chips, List<DatabaseError> errors)
    {
        if (format >= 4)
        {
            return ReadGuidesV4(files, usb, chips, errors);
        }
        var guides = new Dictionary<string, Guide>();
        var guideFiles = files.Keys.Where(IsGuideFile).ToDictionary(FileId);
        if (!guideFiles.ContainsKey(Guide.DefaultId))
        {
            errors.Add(new DatabaseError($"guides/{Guide.DefaultId}.yaml", 0, "File not found: USB-Helper's guide is the default and the fallback of every other guide."));
        }
        var maxTiers = MaxTiers(usb);
        Guide? fallback = null;
        foreach (var (id, file) in guideFiles.OrderBy(guide => guide.Key == Guide.DefaultId ? 0 : 1).ThenBy(guide => guide.Key, StringComparer.Ordinal))
        {
            var isDefault = id == Guide.DefaultId;
            if (ReadGuide(files[file], file, id, chips, maxTiers, isDefault ? null : fallback, errors) is not { } guide)
            {
                continue;
            }
            fallback = isDefault ? guide : fallback;
            guides.Add(id, guide);
        }
        return guides;
    }

    /// <summary>
    /// Reads the versions of a v4 guide kept outside the database (#401: the user's <c>custom-&lt;YYYY-MM-DD&gt;.yaml</c>
    /// files), by file name: each dated and signed off, the newest used and the older kept, as in <c>guides/</c> (#389).
    /// </summary>
    /// <returns>The newest version of <paramref name="id"/>.</returns>
    /// <exception cref="DatabaseException">A file has one or more problems, or none is a version of <paramref name="id"/>.</exception>
    internal Guide ReadGuideVersionsV4(IReadOnlyDictionary<string, string> files, string id)
    {
        if (Format < 4 || usb == null)
        {
            throw new DatabaseException([new DatabaseError($"{id}-<YYYY-MM-DD>.yaml", 0,
                $"The database in use is format {Format}; a dated {id} file needs format 4 or newer.")]);
        }
        var errors = new List<DatabaseError>();
        var guides = ReadGuidesV4(files, usb, chips, errors, inDatabase: false);
        if (errors.Count > 0 || !guides.TryGetValue(id, out var guide))
        {
            throw new DatabaseException(errors.Count > 0 ? errors : [new DatabaseError($"{id}-<YYYY-MM-DD>.yaml", 0, "File not found.")]);
        }
        return guide;
    }

    // v4 (#327): no fallback between guides; each states its own rules. A file is guides/<id>-<YYYY-MM-DD>.yaml, signed
    // off on that date (#389); an undated file is an error (#396). Several versions of one id may sit side by side, and
    // the newest is used. Older ones are read to check them, then kept as history. Ids are compared ignoring case, and
    // one id spelled two ways is an error, so two versions never share an id and a date.
    // inDatabase: the files of the database, of which only guides/ are guides and USB-Helper's is required; else every
    // file is a guide, named <id>-<YYYY-MM-DD>.yaml.
    private static Dictionary<string, Guide> ReadGuidesV4(
        IReadOnlyDictionary<string, string> files, ProfileValue usb, IReadOnlyDictionary<string, List<string>> chips, List<DatabaseError> errors,
        bool inDatabase = true)
    {
        var elements = usb.Find("path_elements")?.Fields.Keys.ToList() ?? [];
        var kinds = usb.Find("device_kinds")?.Fields.Keys.ToList() ?? [];
        var standardCounts = GuideLayout.Standard(usb.Find("counts"));
        var maxTiers = MaxTiers(usb);
        var all = files.Keys.Where(file => !inDatabase || IsGuideFile(file)).Select(file => (File: file, Version: GuideVersion(FileId(file)))).ToList();
        foreach (var (file, _) in all.Where(each => each.Version.Date == null).OrderBy(each => each.File, StringComparer.Ordinal))
        {
            errors.Add(new DatabaseError(file, 0,
                $"A philosophy file is named <id>-<YYYY-MM-DD>.yaml, the date it was signed off (#389): rename it {file[..^".yaml".Length]}-<YYYY-MM-DD>.yaml and add 'signed off:' with that date."));
        }
        var versions = all.Where(each => each.Version.Date != null)
            .GroupBy(each => each.Version.Id, StringComparer.OrdinalIgnoreCase).OrderBy(group => group.Key, StringComparer.Ordinal);
        // An undated default guide has its own error above, not also "file not found".
        if (inDatabase && !all.Any(each => string.Equals(each.Version.Id, Guide.DefaultId, StringComparison.OrdinalIgnoreCase)))
        {
            errors.Add(new DatabaseError($"guides/{Guide.DefaultId}-<YYYY-MM-DD>.yaml", 0, "File not found: USB-Helper's guide is the default and the fallback of every other guide."));
        }
        var guides = new Dictionary<string, Guide>();
        foreach (var group in versions)
        {
            var ordered = group.OrderBy(each => each.Version.Date).ThenBy(each => each.File, StringComparer.Ordinal).ToList();
            // One id, one spelling: "Ochno-2026-11-24.yaml" next to "ochno-2026-11-24.yaml" would make the id depend on
            // the order the files are read in.
            if (ordered.Select(each => each.Version.Id).Distinct(StringComparer.Ordinal).Count() > 1)
            {
                errors.Add(new DatabaseError(ordered[^1].File, 0,
                    $"The versions of '{group.Key.ToLowerInvariant()}' spell its id in different ways: {string.Join(", ", ordered.Select(each => each.File).Order(StringComparer.Ordinal))}. Use one spelling, in lower case."));
                continue;
            }
            Guide? newest = null;
            foreach (var (file, version) in ordered)
            {
                // An older version is history: it may name an operating system or chip that was removed from the menu
                // since (#518); the newest version may not.
                var isNewest = file == ordered[^1].File;
                var fileErrors = isNewest ? errors : [];
                if (ProfileFileReader.Read(files[file], file, fileErrors) is { } root
                    && GuideReaderV4.Read(root, group.Key, elements, kinds, chips, fileErrors, standardCounts, version.Date!.Value) is { } guide)
                {
                    newest = isNewest ? guide : newest;
                    // #658: a philosophy may only be stricter than USB: no tier limit above usb.max_tiers.
                    foreach (var rule in guide.Rules.Where(rule => maxTiers != null && guide.MeasureDefinitions.GetValueOrDefault(rule.Measure) is { } measure
                        && measure.Weight(PathElements.RootHub) > 0 && measure.Weight(PathElements.Device) > 0))
                    {
                        foreach (var (key, limit) in new[] { ("recommended", rule.Recommended), ("max", rule.Max) }.Where(each => each.Item2 > maxTiers))
                        {
                            fileErrors.Add(new DatabaseError(rule.File, rule.Line,
                                $"Rule '{rule.Measure}' {key} {limit} is above USB's maximum: usb.max_tiers ({maxTiers}) in base.yaml. A philosophy may only be stricter (#658)."));
                        }
                    }
                }
                if (!isNewest)
                {
                    errors.AddRange(fileErrors.Where(error => !error.Message.Contains(RetiredSystem, StringComparison.Ordinal)));
                }
            }
            if (newest != null)
            {
                newest.OlderFiles = [.. ordered.Take(ordered.Count - 1).Select(each => each.File)];
                guides.Add(group.Key, newest);
            }
        }
        return guides;
    }

    // The end of the error for a platform or chip a guide names that the database does not have (GuideReaderV4).
    private const string RetiredSystem = "which is not a platform or platform/chip.";

    /// <summary>
    /// A v4 guide file's id and date (#389): "ochno-2026-11-24" is Ochno's version of 2026-11-24; "ochno" has no date,
    /// which is an error (#396).
    /// </summary>
    internal static (string Id, DateOnly? Date) GuideVersion(string name) =>
        name.Length > 11 && name[^11] == '-'
        && DateOnly.TryParseExact(name[^10..], "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var date)
            ? (name[..^11], date) : (name, null);

    // One guide file; null when it cannot be used. A guide without fallback is USB-Helper's, whose values must all be filled in.
    private static Guide? ReadGuide(
        string yaml, string file, string id, IReadOnlyDictionary<string, List<string>> chips, long? maxTiers, Guide? fallback,
        List<DatabaseError> errors, Action<ProfileValue, List<DatabaseError>>? check = null)
    {
        var isDefault = id == Guide.DefaultId;
        var root = ProfileFileReader.Read(yaml, file, errors);
        if (root == null)
        {
            return null;
        }
        GuideSchema.Validate(root, chips, isDefault, maxTiers, errors);
        check?.Invoke(root, errors);
        var name = RequiredText(root, "name", errors);
        var selectable = root.Fields.GetValueOrDefault("selectable");
        if (selectable?.Kind != ValueKind.Boolean)
        {
            errors.Add(new DatabaseError(file, selectable?.Line ?? root.Line, "Field 'selectable' is required and must be true or false."));
        }
        // 1: a ProAV guide (shown with a ProAV mark), 0: a general-purpose one such as USB Standard (#299).
        var proav = root.Fields.GetValueOrDefault("proav");
        if (proav?.Scalar is not (0L or 1L))
        {
            errors.Add(new DatabaseError(file, proav?.Line ?? root.Line, "Field 'proav' is required and must be 1 (ProAV) or 0 (general purpose)."));
        }
        if (name == null || selectable?.Scalar is not bool isSelectable)
        {
            return null;
        }
        return new Guide(id, name, isSelectable, root, fallback);
    }

    private static long? MaxTiers(ProfileValue usb) => usb.Find("usb.max_tiers")?.Scalar as long?;

    // guides/<id>.yaml, directly in guides/.
    private static bool IsGuideFile(string file) => IsInFolder(file, "guides", subfolders: false);

    // A file whose name starts with a dot is left out on purpose; any other file must be one of the files that are read.
    private static bool IsRead(string file) =>
        file == BaseFile || file[(file.LastIndexOf('/') + 1)..].StartsWith('.')
        || IsInFolder(file, "platforms", subfolders: false) || IsGuideFile(file)
        || IsInFolder(file, "computers", subfolders: true);

    private static IEnumerable<string> FilesIn(IReadOnlyDictionary<string, string> files, string subfolder, bool subfolders) =>
        files.Keys.Where(file => IsInFolder(file, subfolder, subfolders)).Order(StringComparer.Ordinal);

    private static bool IsInFolder(string file, string subfolder, bool subfolders) =>
        file.StartsWith($"{subfolder}/", StringComparison.Ordinal) && file.EndsWith(".yaml", StringComparison.Ordinal)
        && (subfolders || file.LastIndexOf('/') == subfolder.Length)
        && !file[(file.LastIndexOf('/') + 1)..].StartsWith('.');

    // "platforms/macos.yaml" is the platform "macos".
    private static string FileId(string file) => file[(file.LastIndexOf('/') + 1)..^".yaml".Length];

    private static ProfileValue Without(ProfileValue mapping, params string[] fields) =>
        ProfileValue.CreateMapping(mapping.Fields.Where(field => !fields.Contains(field.Key)).ToDictionary(), mapping.File, mapping.Line);

    // The status a file writes itself; null (unverified) when it writes none, whatever it inherits.
    private static string? Status(ProfileValue profile) => profile.Find("verification.status")?.Scalar as string;

    // base.yaml without schema_version: the USB facts every profile starts from.
    private static ProfileValue ReadBase(IReadOnlyDictionary<string, string> files, int format, List<DatabaseError> errors, out QualityLevels quality, bool newerMinor = false)
    {
        quality = QualityLevels.None;
        var empty = ProfileValue.CreateMapping(new Dictionary<string, ProfileValue>(), BaseFile, 0);
        if (!files.TryGetValue(BaseFile, out var yaml))
        {
            errors.Add(new DatabaseError(BaseFile, 0, "File not found."));
            return empty;
        }
        var root = ProfileFileReader.Read(yaml, BaseFile, errors);
        if (root == null)
        {
            return empty;
        }

        var body = Without(root, "schema_version", "schema_minor");
        if (format >= 6)
        {
            // Words about devices, not a hardware fact: read here and kept out of the platform profiles.
            quality = QualityLevels.Read(body.Find("quality"), errors, newerMinor);
            body = Without(body, "quality");
        }
        ProfileSchema.Validate(body, format >= 4 ? ProfileSchema.BaseFieldsV4 : ProfileSchema.BaseFields, errors, newerMinor);
        if (!root.Fields.TryGetValue("schema_version", out var version) || version.Scalar is not long number || number != format)
        {
            errors.Add(new DatabaseError(BaseFile, version?.Line ?? root.Line, $"'schema_version' must be {format}."));
        }
        if (format >= 4)
        {
            foreach (var element in GuideReaderV4.KnownElements.Where(element => body.Find($"path_elements.{element}") == null))
            {
                errors.Add(new DatabaseError(BaseFile, root.Line, $"Path element '{element}' is missing from 'path_elements'."));
            }
        }
        if (body.Find("usb.max_tiers") == null)
        {
            errors.Add(new DatabaseError(BaseFile, root.Line, "Field 'usb.max_tiers' is required (null when unknown)."));
        }
        return body;
    }

    // A computer profile's id is never written: it is computed from manufacturer and model, so nobody can set it.
    private static (string? Id, int Line) ComputedId(ProfileValue root, List<DatabaseError> errors)
    {
        if (root.Fields.TryGetValue("id", out var written))
        {
            errors.Add(new DatabaseError(root.File, written.Line, "Computer profiles have no 'id': it is computed from manufacturer and model."));
        }
        var manufacturer = root.Fields.GetValueOrDefault("manufacturer");
        var model = root.Fields.GetValueOrDefault("model");
        if (manufacturer?.Scalar is string manufacturerText && model?.Scalar is string modelText
            && !string.IsNullOrWhiteSpace(manufacturerText) && !string.IsNullOrWhiteSpace(modelText))
        {
            return (ComputerProfileId.From(manufacturerText, modelText), model.Line);
        }
        if (manufacturer != null && model != null)
        {
            var notText = manufacturer.Scalar is string text && !string.IsNullOrWhiteSpace(text) ? model : manufacturer;
            errors.Add(new DatabaseError(root.File, notText.Line, "'manufacturer' and 'model' must be text: the id is computed from them."));
        }
        return (null, 0);
    }

    private static string? RequiredText(ProfileValue mapping, string field, List<DatabaseError> errors, string prefix = "")
    {
        if (mapping.Fields.TryGetValue(field, out var value) && value.Scalar is string text && text.Length > 0)
        {
            return text;
        }
        errors.Add(new DatabaseError(mapping.File, value?.Line ?? mapping.Line, $"Field '{prefix}{field}' is required and must be text."));
        return null;
    }
}
