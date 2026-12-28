namespace UsbHelper.Core.AvTest;

/// <summary>One picture size and the highest frame rate a camera offers at it (#872).</summary>
public sealed record CameraMode(int Width, int Height, double MaxFps)
{
    /// <summary>The camera's biggest picture, its native size (#922).</summary>
    public bool IsNative { get; init; }

    /// <summary>Every frame rate the system lists for this size, fastest first.</summary>
    public IReadOnlyList<double> Rates { get; init; } = [];

    /// <summary>The frame rate to open the camera at; null leaves the camera's own.</summary>
    public double? Rate { get; init; }

    // Without the list: the cameras are read again every few seconds, and an unchanged one must stay equal.
    public bool Equals(CameraMode? other) => other != null && (Width, Height, MaxFps, IsNative, Rate) == (other.Width, other.Height, other.MaxFps, other.IsNative, other.Rate);

    public override int GetHashCode() => HashCode.Combine(Width, Height, MaxFps, IsNative, Rate);

    /// <summary>"1920×1080 up to 30 fps", with " (native)" on the camera's biggest size; "at 15 fps" when a rate is chosen.</summary>
    public override string ToString() => string.Create(System.Globalization.CultureInfo.InvariantCulture,
        $"{Width}×{Height} {(Rate is null ? "up to" : "at")} {Rate ?? MaxFps:0.##} fps{(IsNative ? " (native)" : "")}");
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

    /// <summary>The lowest picture height worth testing: 720p (#1381).</summary>
    public const int LowestHeight = 720;

    /// <summary>
    /// What the size list offers (#1381): every size the camera itself reports from 720p up, biggest and fastest first, so
    /// the first is the one to pick. A size is listed at its fastest rate and at 60 and 30 fps, or at 50 and 25, whichever
    /// family the camera's fastest rate belongs to, never both; a size with neither is listed at its fastest. The biggest is marked native (#922).
    /// </summary>
    public IReadOnlyList<CameraMode> CommonModes
    {
        get
        {
            var sizes = Modes.Where(mode => mode.Height >= LowestHeight).OrderByDescending(mode => (long)mode.Width * mode.Height).ToList();
            var family = Family(sizes.SelectMany(RatesOf).Where(rate => Family(rate) != 0).DefaultIfEmpty().Max());
            return [.. sizes.SelectMany((size, index) => Offered(size, family).Select(
                rate => size with { MaxFps = rate, Rate = rate > 0 ? rate : null, IsNative = index == 0 }))];
        }
    }

    private static IEnumerable<double> RatesOf(CameraMode size) => size.Rates.Count > 0 ? size.Rates : [size.MaxFps];

    // 59.94 and 60 are one choice, as are 29.97 and 30: the higher is kept.
    private static IEnumerable<double> Offered(CameraMode size, int family)
    {
        var rates = RatesOf(size).OrderDescending().ToList();
        var own = rates.Where(rate => family != 0 && Family(rate) == family).ToList();
        // The fastest, and the usual pair below it; other steps of the family (such as 90) are not listed.
        var paired = own.Where((rate, index) => index == 0 || Math.Round(rate) == family || Math.Round(rate) == 2 * family)
            .DistinctBy(rate => Math.Round(rate)).ToList();
        return paired.Count > 0 ? paired : rates.Take(1);
    }

    // 30 for NTSC rates (30, 60 and their 29.97 kind), 25 for PAL rates (25, 50), 0 for others such as 24 or 15.
    private static int Family(double rate) => IsMultiple(rate, 30) || IsMultiple(rate, 30000.0 / 1001) ? 30 : IsMultiple(rate, 25) ? 25 : 0;

    private static bool IsMultiple(double rate, double of) => rate > of - 0.05 && Math.Abs(rate - (Math.Round(rate / of) * of)) < 0.05;

    /// <summary>The camera's sizes are known and none reaches 720p, so it is not tested.</summary>
    public bool TooLow => Modes.Count > 0 && CommonModes.Count == 0;

    /// <summary>Each size once with its highest frame rate, biggest picture first.</summary>
    public static IReadOnlyList<CameraMode> Summarize(IEnumerable<CameraMode> modes) =>
        [.. modes.Where(mode => mode.Width > 0 && mode.Height > 0)
            .GroupBy(mode => (mode.Width, mode.Height))
            .Select(group => new CameraMode(group.Key.Width, group.Key.Height, group.Max(mode => mode.MaxFps))
            {
                Rates = [.. group.SelectMany(mode => mode.Rates.Append(mode.MaxFps)).Where(rate => rate > 0).Distinct().OrderDescending()],
            })
            .OrderByDescending(mode => (long)mode.Width * mode.Height)
            .Select((mode, index) => index == 0 ? mode with { IsNative = true } : mode)];
}
