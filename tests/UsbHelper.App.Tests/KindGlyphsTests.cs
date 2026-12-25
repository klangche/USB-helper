using UsbHelper.Core.Detection;

namespace UsbHelper.App.Tests;

public class KindGlyphsTests
{
    [Theory]
    [InlineData(UsbDeviceKind.Camera, null, "Camera")]
    [InlineData(UsbDeviceKind.Audio, AudioDirections.Input, "Microphone")]
    [InlineData(UsbDeviceKind.Audio, AudioDirections.Output, "Speaker")]
    [InlineData(UsbDeviceKind.CameraAndAudio, AudioDirections.Input, "Camera, Microphone")]
    [InlineData(UsbDeviceKind.Audio, null, "Sound")]
    [InlineData(UsbDeviceKind.Neither, null, "")]
    public void TheIconsFollowWhatTheDeviceSays(UsbDeviceKind kind, AudioDirections? audio, string expected) =>
        Assert.Equal(expected, string.Join(", ", KindGlyphs.For(kind, audio)));

    [Fact]
    public void ALineTaggedForBothHasThreeIconsStacked() =>
        Assert.Equal([KindGlyph.Camera, KindGlyph.Microphone, KindGlyph.Speaker], KindGlyphs.ForTag("M"));

    [Theory]
    [InlineData(null, KindGlyph.Stop)]
    [InlineData("X", KindGlyph.StopFilled)]
    public void TheGeneralLinesHaveAStopSignFilledForTheMax(string? tag, KindGlyph sign) => Assert.Equal([sign], KindGlyphs.Marks(tag));
}
