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

    /// <summary>The standard 16:9 and 4:3 sizes, biggest first: 8K, 5K, 4K, 2K, 1080p, 720p and so on; and the 4:3 ones from 12 MP down to 320×240.</summary>
    public static readonly IReadOnlyList<(int Width, int Height)> StandardSizes =
    [
        (7680, 4320), (5120, 2880), (3840, 2160), (2560, 1440), (1920, 1080), (1280, 720), (960, 540), (854, 480), (640, 360),
        (4000, 3000), (3264, 2448), (2592, 1944), (2048, 1536), (1600, 1200), (1280, 960), (1024, 768), (800, 600), (640, 480), (320, 240),
    ];

    /// <summary>
    /// What the size list offers (#922): the camera's own biggest size first and marked native, then the standard 16:9 and
    /// 4:3 sizes the camera lists, biggest first. The first is the one to pick.
    /// </summary>
    public IReadOnlyList<CameraMode> CommonModes
    {
        get
        {
            if (Modes.Count == 0)
            {
                return Modes;
            }
            var native = Modes.OrderByDescending(mode => (long)mode.Width * mode.Height).First() with { IsNative = true };
            return [native, .. Modes
                .Where(mode => (mode.Width, mode.Height) != (native.Width, native.Height) && StandardSizes.Contains((mode.Width, mode.Height)))
                .OrderByDescending(mode => (long)mode.Width * mode.Height)];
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
