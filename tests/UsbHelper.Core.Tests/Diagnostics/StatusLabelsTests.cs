using UsbHelper.Core.Diagnostics;

namespace UsbHelper.Core.Tests.Diagnostics;

// #543: the status words say what the app knows, not more.
public class StatusLabelsTests
{
    [Theory]
    [InlineData(ConnectionStatus.Green, false, false, StatusLabel.WithinLimits)]
    [InlineData(ConnectionStatus.Orange, false, false, StatusLabel.AboveRecommendation)]
    [InlineData(ConnectionStatus.Orange, false, true, StatusLabel.Reconnected)]
    [InlineData(ConnectionStatus.Purple, false, false, StatusLabel.ExceedsLimit)]
    [InlineData(ConnectionStatus.Purple, false, true, StatusLabel.ExceedsLimit)]
    [InlineData(ConnectionStatus.Purple, true, false, StatusLabel.FaultObserved)]
    [InlineData(ConnectionStatus.Red, false, false, StatusLabel.Missing)]
    [InlineData(ConnectionStatus.Grey, false, false, StatusLabel.NotEnoughEvidence)]
    public void EachStatusHasItsLabel(ConnectionStatus status, bool fault, bool reconnected, StatusLabel label) =>
        Assert.Equal(label, StatusLabels.Of(status, fault, reconnected));

    [Theory]
    [InlineData(StatusLabel.WithinLimits, ConnectionStatus.Green)]
    [InlineData(StatusLabel.AboveRecommendation, ConnectionStatus.Orange)]
    [InlineData(StatusLabel.Reconnected, ConnectionStatus.Orange)]
    [InlineData(StatusLabel.ExceedsLimit, ConnectionStatus.Purple)]
    [InlineData(StatusLabel.FaultObserved, ConnectionStatus.Purple)]
    [InlineData(StatusLabel.Missing, ConnectionStatus.Red)]
    [InlineData(StatusLabel.NotEnoughEvidence, ConnectionStatus.Grey)]
    public void EachLabelHasItsColour(StatusLabel label, ConnectionStatus colour) => Assert.Equal(colour, StatusLabels.Colour(label));
}
