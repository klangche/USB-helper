using UsbHelper.Core.AvTest;

namespace UsbHelper.Core.Tests;

public class TestTargetTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 17, 13, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Minutes_count_from_the_start_and_no_target_has_no_deadline()
    {
        Assert.Equal(Start.AddMinutes(15), new TestTarget(TestTargetKind.Minutes, 15, TimeSpan.Zero).Deadline(Start));
        Assert.Null(TestTarget.None.Deadline(Start));
        Assert.Null(new TestTarget(TestTargetKind.Minutes, 0, TimeSpan.Zero).Deadline(Start));
    }

    [Fact]
    public void An_end_time_that_has_passed_today_means_tomorrow()
    {
        var local = Start.ToLocalTime();
        var later = new TestTarget(TestTargetKind.EndAt, 0, local.TimeOfDay.Add(TimeSpan.FromHours(1))).Deadline(Start)!.Value;
        Assert.InRange((later - Start).TotalMinutes, 59, 61);
        var earlier = new TestTarget(TestTargetKind.EndAt, 0, local.TimeOfDay.Subtract(TimeSpan.FromHours(1))).Deadline(Start)!.Value;
        Assert.InRange((earlier - Start).TotalHours, 22.9, 23.1);
    }

    [Fact]
    public void Duration_is_hours_minutes_and_seconds()
    {
        Assert.Equal("1 h 05 min 09 s", TestRun.Duration(TimeSpan.FromSeconds(3909)));
        Assert.Equal("0 h 00 min 00 s", TestRun.Duration(TimeSpan.Zero));
    }

    [Fact]
    public void The_fingerprint_tells_two_rooms_with_the_same_models_apart()
    {
        var a = TestRun.Code("Room 1", [("USB\\VID_1\\SERIAL1", "Camera"), ("USB\\VID_2\\SERIAL2", "Hub")]);
        var same = TestRun.Code(" room 1 ", [("USB\\VID_2\\SERIAL2", "Hub"), ("USB\\VID_1\\SERIAL1", "Camera")]);
        var other = TestRun.Code("Room 1", [("USB\\VID_1\\SERIAL9", "Camera"), ("USB\\VID_2\\SERIAL2", "Hub")]);
        Assert.Equal(a, same);
        Assert.NotEqual(a, other);
        Assert.NotEqual(a, TestRun.Code("Room 2", [("USB\\VID_1\\SERIAL1", "Camera"), ("USB\\VID_2\\SERIAL2", "Hub")]));
    }
}
