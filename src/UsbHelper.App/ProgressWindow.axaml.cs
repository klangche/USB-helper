using Avalonia.Animation;
using Avalonia.Controls;

namespace UsbHelper.App;

/// <summary>A small in-app dialog with a message and a progress bar that moves smoothly (Reduce Motion: it jumps).</summary>
public partial class ProgressWindow : InAppDialog
{
    public ProgressWindow()
    {
        InitializeComponent();
    }

    public ProgressWindow(string title, string message) : this()
    {
        Title = title;
        Message.Text = message;
        if (!MotionPolicy.Reduced)
        {
            Bar.Transitions = [new DoubleTransition { Property = Avalonia.Controls.Primitives.RangeBase.ValueProperty, Duration = TimeSpan.FromMilliseconds(500), Easing = new Avalonia.Animation.Easings.CubicEaseOut() }];
        }
    }

    /// <summary>Moves the bar to <paramref name="fraction"/>, 0 to 1.</summary>
    public void Set(double fraction) => Bar.Value = Math.Clamp(fraction, 0, 1);
}
