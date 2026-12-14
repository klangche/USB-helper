using UsbHelper.App.ViewModels;
using UsbHelper.Core.Diagnostics;

namespace UsbHelper.App.Tests;

public class LimitBadgeTests
{
    private static LimitMark Mark(LimitPlace place) =>
        new("Ochno", "tiers", LimitUnit.Tiers, LimitLevel.Recommended, 5, place, 5, false, [], [], null);

    // At the limit and over it are different warnings: the tree and the overview tell them apart.
    [Fact]
    public void AtTheLimitIsAWarningButNotOver()
    {
        var at = LimitBadge.Of(Mark(LimitPlace.Reached));
        var over = LimitBadge.Of(Mark(LimitPlace.Passed));

        Assert.True(at.IsWarning);
        Assert.False(at.IsOver);
        Assert.True(over.IsWarning);
        Assert.True(over.IsOver);
        Assert.False(LimitBadge.Of(Mark(LimitPlace.Room)).IsWarning);
    }
}
