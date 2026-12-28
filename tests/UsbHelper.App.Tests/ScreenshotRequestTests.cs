using Avalonia.Styling;

namespace UsbHelper.App.Tests;

// #709: the README screenshots are taken by CI with --screenshot and --theme.
public class ScreenshotRequestTests
{
    [Fact]
    public void NoFlagMeansNoScreenshot() => Assert.Null(ScreenshotRequest.Parse([]));

    [Fact]
    public void FileAndDarkTheme()
    {
        var request = ScreenshotRequest.Parse(["--screenshot", "out.png", "--theme", "dark"]);
        Assert.Equal("out.png", request!.File);
        Assert.Equal(ThemeVariant.Dark, request.Theme);
    }

    [Fact]
    public void LightTheme() =>
        Assert.Equal(ThemeVariant.Light, ScreenshotRequest.Parse(["--theme", "light", "--screenshot", "a.png"])!.Theme);

    [Fact]
    public void WithoutThemeFollowsTheSystem() =>
        Assert.Equal(ThemeVariant.Default, ScreenshotRequest.Parse(["--screenshot", "a.png"])!.Theme);

    [Fact]
    public void DesignFlagShowsV2() =>
        Assert.True(ScreenshotRequest.Parse(["--screenshot", "a.png", "--design"])!.Design);

    [Fact]
    public void WithoutDesignFlagItIsV1() =>
        Assert.False(ScreenshotRequest.Parse(["--screenshot", "a.png"])!.Design);

    [Fact]
    public void TabsAreSplitOnComma() =>
        Assert.Equal(["Tree", "Settings"], ScreenshotRequest.Parse(["--screenshot", "a.png", "--design", "--tab", "Tree,Settings"])!.Tabs);

    [Theory]
    [InlineData("--screenshot")]
    [InlineData("--screenshot", "a.png", "--theme", "blue")]
    public void BadArgumentsFail(params string[] args) =>
        Assert.Throws<ArgumentException>(() => ScreenshotRequest.Parse(args));

    [Fact]
    public void ExampleAsksForTheFixedSetup()
    {
        Assert.True(ScreenshotRequest.Parse(["--screenshot", "a.png", "--example"])!.Example);
        Assert.False(ScreenshotRequest.Parse(["--screenshot", "a.png"])!.Example);
    }
}
