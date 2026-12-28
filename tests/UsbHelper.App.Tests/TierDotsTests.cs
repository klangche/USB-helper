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
    public void TheDotsAreEvenFromTheComputersLineThroughTheRows(double scale)
    {
        // An empty tree (only the computer's line, whose height is not a row's), one row and several.
        foreach (var rows in new[] { 0, 1, 5 })
        {
            var offset = 0;
            var all = new List<int>();
            foreach (var height in Enumerable.Repeat(24.0, rows).Prepend(19))
            {
                var (tops, size) = TierBar.Dots(0, height, scale);
                Assert.True(size > 0);
                all.AddRange(tops.Select(each => each + offset));
                offset += (int)Math.Round(height * scale);
            }

            Assert.True(all.Count > 1);
            Assert.Single(all.Zip(all.Skip(1), (first, second) => second - first).Distinct());
        }
    }
}
