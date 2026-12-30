using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Media;
using Avalonia.Styling;

namespace UsbHelper.App;

/// <summary>
/// The page change (owner 2026-12-30): the old page fades out and the new one in, both moving a short way the way the sidebar
/// was walked, up to a page further down it and down to one further up. A new click cancels the run, so none queue up.
/// </summary>
public sealed class PageMove : IPageTransition
{
    private const double Distance = 24;

    /// <summary>Whether the page being opened is further down the sidebar.</summary>
    public bool Down { get; set; } = true;

    public Task Start(Visual? from, Visual? to, bool forward, CancellationToken cancellationToken)
    {
        var duration = TimeSpan.FromSeconds(0.2) * MotionPolicy.Slowdown;
        var step = Down ? Distance : -Distance;
        var runs = new List<Task> { new CrossFade(duration).Start(from, to, cancellationToken) };
        if (from != null)
        {
            runs.Add(Move(duration, 0, -step).RunAsync(from, cancellationToken));
        }
        if (to != null)
        {
            runs.Add(Move(duration, step, 0).RunAsync(to, cancellationToken));
        }
        return Task.WhenAll(runs);
    }

    // No fill: once run or cancelled, the page is where the layout has it.
    private static Animation Move(TimeSpan duration, double start, double end) => new()
    {
        Duration = duration,
        Easing = new CubicEaseOut(),
        Children =
        {
            new KeyFrame { Cue = new Cue(0), Setters = { new Setter(TranslateTransform.YProperty, start) } },
            new KeyFrame { Cue = new Cue(1), Setters = { new Setter(TranslateTransform.YProperty, end) } },
        },
    };
}
