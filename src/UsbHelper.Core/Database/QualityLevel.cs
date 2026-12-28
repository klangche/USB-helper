namespace UsbHelper.Core.Database;

/// <summary>
/// One level a camera or an audio format can reach, from <c>quality</c> in base.yaml (schema minor 1): the lowest picture
/// or sample rate it takes, and the words shown for it. A level with no numbers is met by everything.
/// </summary>
public sealed record QualityLevel(string Text, long Width = 0, long Height = 0, long Fps = 0, long Hz = 0);

/// <summary>
/// The camera and audio levels, each in the file's order, best first: the first level a device meets is shown.
/// <c>CameraNote</c> is one general sentence shown after the camera's level.
/// </summary>
public sealed record QualityLevels(IReadOnlyList<QualityLevel> Camera, IReadOnlyList<QualityLevel> Audio, string CameraNote = "")
{
    public static QualityLevels None { get; } = new([], []);

    // Each level is a mapping with "text" and its kind's numbers; a newer minor's unknown keys are ignored.
    internal static QualityLevels Read(ProfileValue? quality, List<DatabaseError> errors, bool newerMinor)
    {
        if (quality == null)
        {
            return None;
        }
        void Unknown(ProfileValue mapping, params string[] known)
        {
            foreach (var field in mapping.Fields.Where(field => !newerMinor && !known.Contains(field.Key)))
            {
                errors.Add(new DatabaseError(field.Value.File, field.Value.Line, $"Unknown field '{field.Key}' in 'quality'."));
            }
        }
        Unknown(quality, "camera", "camera_note", "audio");
        var note = quality.Find("camera_note");
        if (note != null && note.Scalar is not string)
        {
            errors.Add(new DatabaseError(note.File, note.Line, "'quality.camera_note' must be text."));
        }
        List<QualityLevel> Levels(string kind, params string[] numbers)
        {
            var list = new List<QualityLevel>();
            var value = quality.Find(kind);
            if (value is not { Kind: ValueKind.List })
            {
                errors.Add(new DatabaseError(quality.File, value?.Line ?? quality.Line, $"'quality.{kind}' must be a list of levels."));
                return list;
            }
            foreach (var level in value.Items)
            {
                Unknown(level, [.. numbers, "text"]);
                long Number(string field)
                {
                    var number = level.Find(field);
                    if (number != null && number.Scalar is not long)
                    {
                        errors.Add(new DatabaseError(number.File, number.Line, $"'{field}' must be a whole number."));
                    }
                    return number?.Scalar as long? ?? 0;
                }
                if (level.Find("text")?.Scalar is not string text || string.IsNullOrWhiteSpace(text))
                {
                    errors.Add(new DatabaseError(level.File, level.Line, $"Each level in 'quality.{kind}' needs 'text'."));
                    continue;
                }
                list.Add(new QualityLevel(text.Trim(), Number("width"), Number("height"), Number("fps"), Number("hz")));
            }
            return list;
        }
        return new QualityLevels(Levels("camera", "width", "height", "fps"), Levels("audio", "hz"), (note?.Scalar as string)?.Trim() ?? "");
    }
}
