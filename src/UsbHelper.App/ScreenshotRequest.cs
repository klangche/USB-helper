using Avalonia.Styling;

namespace UsbHelper.App;

/// <summary>
/// #709: <c>--screenshot &lt;file.png&gt; [--theme dark|light] [--design] [--tab a,b,c]</c>. CI starts the app this way to take the README screenshots:
/// the app opens in that theme, saves its window as PNG once the tree is loaded, and quits.
/// <c>--design</c> shows the new design (V2) whatever the saved theme or licence, for the dev screenshots.
/// <c>--example</c> shows a fixed made-up setup (hubs, a camera, speakers) instead of what the CI machine has plugged in.
/// <c>--tab</c> (V2) takes one screenshot per named tab (Tree, Overview, Tests, Log, Export, Settings, About), the file name getting <c>-tab</c> before its extension.
/// It also takes <c>Status</c> (the panel open), the popups <c>Welcome</c>, <c>Report</c>, <c>Refresh</c> and <c>Close</c>, and
/// <c>StatusMotion</c>, <c>PopupMotion</c>, <c>ScrollMotion</c>, <c>ThemeMotion</c> (frames of the panel, a popup, a scrollbar and
/// light and dark in motion), and <c>DemoMotion</c> (the README clip, DemoClips).
/// </summary>
public sealed record ScreenshotRequest(string File, ThemeVariant Theme, bool Design = false, IReadOnlyList<string>? Tabs = null, bool Example = false)
{
    /// <summary>The request in the arguments, or null when there is no --screenshot.</summary>
    public static ScreenshotRequest? Parse(IReadOnlyList<string> args)
    {
        string? file = null;
        var theme = ThemeVariant.Default;
        var design = false;
        var example = false;
        IReadOnlyList<string>? tabs = null;
        for (var i = 0; i < args.Count; i++)
        {
            switch (args[i])
            {
                case "--screenshot":
                    file = Value(args, ++i);
                    break;
                case "--example":
                    example = true;
                    break;
                case "--design":
                    design = true;
                    break;
                case "--tab":
                    tabs = Value(args, ++i).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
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
        return file == null ? null : new ScreenshotRequest(file, theme, design, tabs, example);
    }

    private static string Value(IReadOnlyList<string> args, int i) =>
        i < args.Count ? args[i] : throw new ArgumentException($"{args[i - 1]} needs a value.");
}
