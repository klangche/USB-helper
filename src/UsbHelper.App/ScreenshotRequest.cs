using Avalonia.Styling;

namespace UsbHelper.App;

/// <summary>
/// #709: <c>--screenshot &lt;file.png&gt; [--theme dark|light] [--design]</c>. CI starts the app this way to take the README screenshots:
/// the app opens in that theme, saves its window as PNG once the tree is loaded, and quits.
/// <c>--design</c> shows the new design (V2) whatever the saved theme or licence, for the dev screenshots.
/// </summary>
public sealed record ScreenshotRequest(string File, ThemeVariant Theme, bool Design = false)
{
    /// <summary>The request in the arguments, or null when there is no --screenshot.</summary>
    public static ScreenshotRequest? Parse(IReadOnlyList<string> args)
    {
        string? file = null;
        var theme = ThemeVariant.Default;
        var design = false;
        for (var i = 0; i < args.Count; i++)
        {
            switch (args[i])
            {
                case "--screenshot":
                    file = Value(args, ++i);
                    break;
                case "--design":
                    design = true;
                    break;
                case "--theme":
                    theme = Value(args, ++i) switch
                    {
                        "dark" => ThemeVariant.Dark,
                        "light" => ThemeVariant.Light,
                        var other => throw new ArgumentException($"--theme {other}: use dark or light."),
                    };
                    break;
            }
        }
        return file == null ? null : new ScreenshotRequest(file, theme, design);
    }

    private static string Value(IReadOnlyList<string> args, int i) =>
        i < args.Count ? args[i] : throw new ArgumentException($"{args[i - 1]} needs a value.");
}
