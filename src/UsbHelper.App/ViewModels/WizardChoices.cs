using UsbHelper.App.Resources;

namespace UsbHelper.App.ViewModels;

/// <summary>One option of a wizard drop-down: the value written to the file and the words shown.</summary>
public sealed record WizardChoice(string Value, string Label);

/// <summary>The fixed answers the wizard offers as drop-downs instead of typed text.</summary>
public static class WizardChoices
{
    /// <summary>usb2 or usb3; empty for both.</summary>
    public static IReadOnlyList<WizardChoice> Buses { get; } =
        [new("", Strings.WizardChoiceBothBuses), new("usb2", "USB 2"), new("usb3", "USB 3")];

    /// <summary>The cable types the reader accepts.</summary>
    public static IReadOnlyList<WizardChoice> CableTypes { get; } =
    [
        new("passive", Strings.WizardChoicePassive),
        new("active_copper", Strings.WizardChoiceActiveCopper),
        new("active_optical", Strings.WizardChoiceActiveOptical),
        new("usb4", Strings.WizardChoiceUsb4),
    ];

    /// <summary>The device kinds a special case is for; empty for every device.</summary>
    public static IReadOnlyList<WizardChoice> Devices { get; } =
    [
        new("", Strings.WizardChoiceEveryDevice),
        new("camera", Strings.WizardChoiceCameras),
        new("audio", Strings.WizardChoiceAudio),
        new("camera, audio", Strings.WizardChoiceCamerasAndAudio),
    ];

    /// <summary>
    /// <see cref="Devices"/> and HID, only for a case that already says HID: the app detects no HID device yet, so such a
    /// limit matches nothing and is not offered for new cases (#1456).
    /// </summary>
    public static IReadOnlyList<WizardChoice> DevicesWithHid { get; } = [.. Devices, new("hid", Strings.WizardChoiceHid)];
}
