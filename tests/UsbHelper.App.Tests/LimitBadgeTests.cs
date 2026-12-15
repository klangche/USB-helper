using UsbHelper.App.ViewModels;
using UsbHelper.Core.Diagnostics;

namespace UsbHelper.App.Tests;

public class LimitBadgeTests
{
    private static LimitMark Mark(LimitPlace place) =>
        new("Ochno", "tiers", LimitUnit.Tiers, LimitLevel.Recommended, 5, place, 5, false, [], [], null);

    // Only passing the limit is a warning; sitting at it is not.
    [Fact]
    public void OnlyPassingTheLimitIsAWarning()
    {
        Assert.False(LimitBadge.Of(Mark(LimitPlace.Reached)).IsWarning);
        Assert.True(LimitBadge.Of(Mark(LimitPlace.Passed)).IsWarning);
        Assert.False(LimitBadge.Of(Mark(LimitPlace.Room)).IsWarning);
    }
}
