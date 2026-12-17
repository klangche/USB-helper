namespace UsbHelper.Core.AvTest;

/// <summary>One picture size and the highest frame rate a camera offers at it (#872).</summary>
public sealed record CameraMode(int Width, int Height, double MaxFps)
{
    /// <summary>The camera's biggest picture, its native size (#922).</summary>
    public bool IsNative { get; init; }

    /// <summary>"1920×1080 up to 30 fps", with " (native)" on the camera's biggest size.</summary>
    public override string ToString() => string.Create(System.Globalization.CultureInfo.InvariantCulture,
        $"{Width}×{Height} up to {MaxFps:0.#} fps{(IsNative ? " (native)" : "")}");
}

/// <summary>A camera the system lists, with what it says it can do. Read without opening the camera (#872).</summary>
public sealed record CameraDevice(string Name, IReadOnlyList<CameraMode> Modes, string? Id = null)
{
    public override string ToString() => Name;

    /// <summary>The sizes most cameras and calls use: 640×480, 1280×720, 1920×1080 and 3840×2160.</summary>
    public static readonly IReadOnlyList<(int Width, int Height)> CommonSizes = [(640, 480), (1280, 720), (1920, 1080), (3840, 2160)];

    /// <summary>The common sizes this camera lists; all its sizes when it lists none of them.</summary>
    public IReadOnlyList<CameraMode> CommonModes
    {
        get
        {
            var common = Modes.Where(mode => CommonSizes.Contains((mode.Width, mode.Height)) || mode.IsNative).ToList();
            return common.Count > 0 ? common : Modes;
        }
    }

    /// <summary>Each size once with its highest frame rate, biggest picture first.</summary>
    public static IReadOnlyList<CameraMode> Summarize(IEnumerable<CameraMode> modes) =>
        [.. modes.Where(mode => mode.Width > 0 && mode.Height > 0)
            .GroupBy(mode => (mode.Width, mode.Height))
            .Select(group => new CameraMode(group.Key.Width, group.Key.Height, group.Max(mode => mode.MaxFps)))
            .OrderByDescending(mode => (long)mode.Width * mode.Height)
            .Select((mode, index) => index == 0 ? mode with { IsNative = true } : mode)];
}
