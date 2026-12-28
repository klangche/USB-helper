using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace UsbHelper.App;

/// <summary>
/// Gives a scrollbar the class <c>scrolled</c> while it moves and for a moment after, so a style can show it then and fade
/// it out again (owner 2026-12-26: a shown scrollbar never went away).
/// </summary>
public sealed class ScrollBarFade
{
    /// <summary>How long the bar stays after the last movement.</summary>
    internal static readonly TimeSpan Stays = TimeSpan.FromSeconds(1);

    public static readonly AttachedProperty<bool> IsOnProperty = AvaloniaProperty.RegisterAttached<ScrollBarFade, ScrollBar, bool>("IsOn");

    private static readonly AttachedProperty<DispatcherTimer?> TimerProperty =
        AvaloniaProperty.RegisterAttached<ScrollBarFade, ScrollBar, DispatcherTimer?>("Timer");

    static ScrollBarFade()
    {
        RangeBase.ValueProperty.Changed.AddClassHandler<ScrollBar>((bar, _) => Moved(bar));
    }

    public static bool GetIsOn(ScrollBar bar) => bar.GetValue(IsOnProperty);

    public static void SetIsOn(ScrollBar bar, bool value) => bar.SetValue(IsOnProperty, value);

    private static void Moved(ScrollBar bar)
    {
        if (!GetIsOn(bar))
        {
            return;
        }
        var timer = bar.GetValue(TimerProperty);
        if (timer == null)
        {
            timer = new DispatcherTimer { Interval = Stays * MotionPolicy.Slowdown };
            timer.Tick += (_, _) =>
            {
                // A thumb held still is still being scrolled with: look again later.
                if (bar.GetVisualDescendants().OfType<Thumb>().Any(thumb => thumb.Classes.Contains(":pressed")))
                {
                    return;
                }
                timer.Stop();
                bar.Classes.Remove("scrolled");
            };
            bar.SetValue(TimerProperty, timer);
        }
        bar.Classes.Add("scrolled");
        timer.Interval = Stays * MotionPolicy.Slowdown; // the timer is kept, a screenshot run slows the motion later
        timer.Stop();
        timer.Start();
    }
}
