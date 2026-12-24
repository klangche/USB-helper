namespace UsbHelper.App.Tests;

/// <summary>The tier ruler's dotted lines: every dot and gap the same, across rows and at any display scaling.</summary>
public class TierDotsTests
{
    [Theory]
    [InlineData(1.0)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(1.75)]
    [InlineData(2.0)]
    [InlineData(2.25)]
    public void TheDotsAreEvenFromTheHeaderThroughTheRows(double scale)
    {
        // The header (lines from 12 of 28), the computer's line (some other height), then tree rows of 24, stacked in whole pixels.
        var offset = 0;
        var all = new List<int>();
        foreach (var (top, height) in new (double, double)[] { (12, 28), (0, 19), (0, 24), (0, 24), (0, 24) })
        {
            var (tops, size) = TierBar.Dots(top, height, scale);
            Assert.True(size > 0);
            all.AddRange(tops.Select(each => each + offset));
            offset += (int)Math.Round(height * scale);
        }

        var gaps = all.Zip(all.Skip(1), (first, second) => second - first).ToList();
        // Where a part starts, its height may leave one gap a little different; between tree rows there is none.
        var rows = gaps.TakeLast((int)(3 * Math.Round(24 * scale) / gaps[^1]) - 1).Distinct().ToList();
        Assert.Single(rows);
        Assert.InRange(gaps.Max(), rows[0], (2 * rows[0]) - 1);
        Assert.InRange(gaps.Min(), 1 + (rows[0] / 2), rows[0]);
    }
}
