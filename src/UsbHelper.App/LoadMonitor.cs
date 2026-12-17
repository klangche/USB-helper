using Avalonia.Threading;

namespace UsbHelper.App;

/// <summary>
/// Notices a slow machine: a timer that should tick every 200 ms measures how late it runs, which is how busy the UI thread is.
/// Late for a few seconds switches the lighter mode on (<see cref="MotionPolicy.Lighter"/>); calm for a longer time switches it off.
/// The timer itself costs next to nothing.
/// </summary>
internal static class LoadMonitor
{
    private const int IntervalMs = 200;
    private const double LateMs = 60;
    private const double CalmMs = 15;
    private const int GraceTicks = 50;       // 10 s after start: start-up work is not a slow machine
    private const int SlowTicks = 15;        // 3 s of lateness
    private const int CalmTicks = 100;       // 20 s of calm

    private static DispatcherTimer? timer;
    private static long last;
    private static double average;
    private static int ticks;
    private static int slow;
    private static int calm;

    public static void Start()
    {
        if (timer != null)
        {
            return;
        }
        last = Environment.TickCount64;
        timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(IntervalMs) };
        timer.Tick += (_, _) => Tick(Environment.TickCount64);
        timer.Start();
    }

    internal static void Reset(long now)
    {
        last = now;
        average = 0;
        ticks = 0;
        slow = 0;
        calm = 0;
        MotionPolicy.SetLighter(false);
    }

    internal static void Tick(long now)
    {
        var late = Math.Max(0, now - last - IntervalMs);
        last = now;
        average = average * 0.7 + late * 0.3;
        if (++ticks < GraceTicks)
        {
            return;
        }
        if (average > LateMs)
        {
            slow++;
            calm = 0;
        }
        else if (average < CalmMs)
        {
            calm++;
            slow = 0;
        }
        else
        {
            slow = 0;
            calm = 0;
        }
        if (slow >= SlowTicks)
        {
            MotionPolicy.SetLighter(true);
        }
        else if (calm >= CalmTicks)
        {
            MotionPolicy.SetLighter(false);
        }
    }
}
