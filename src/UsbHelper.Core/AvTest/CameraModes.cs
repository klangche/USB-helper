namespace UsbHelper.Core.AvTest;

/// <summary>One picture size and the highest frame rate a camera offers at it (#872).</summary>
public sealed record CameraMode(int Width, int Height, double MaxFps)
{
    /// <summary>"1920×1080 up to 30 fps".</summary>
    public override string ToString() => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{Width}×{Height} up to {MaxFps:0.#} fps");
}

/// <summary>A camera the system lists, with what it says it can do. Read without opening the camera (#872).</summary>
public sealed record CameraDevice(string Name, IReadOnlyList<CameraMode> Modes, string? Id = null)
{
    public override string ToString() => Name;

    /// <summary>Each size once with its highest frame rate, biggest picture first.</summary>
    public static IReadOnlyList<CameraMode> Summarize(IEnumerable<CameraMode> modes) =>
        [.. modes.Where(mode => mode.Width > 0 && mode.Height > 0)
            .GroupBy(mode => (mode.Width, mode.Height))
            .Select(group => new CameraMode(group.Key.Width, group.Key.Height, group.Max(mode => mode.MaxFps)))
            .OrderByDescending(mode => (long)mode.Width * mode.Height)];
}
