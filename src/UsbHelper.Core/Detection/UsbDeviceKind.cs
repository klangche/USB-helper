namespace UsbHelper.Core.Detection;

/// <summary>
/// What a device is, as the operating system reports it through the classes of its USB interfaces (#274). Never guessed
/// from a name, a vendor id or a speed.
/// </summary>
public enum UsbDeviceKind
{
    /// <summary>The operating system does not say: the device's interfaces could not be read.</summary>
    Unknown,

    /// <summary>The interfaces were read and none is video or audio.</summary>
    Neither,

    /// <summary>A USB video class interface (0x0E) and no audio class interface.</summary>
    Camera,

    /// <summary>A USB audio class interface (0x01) and no video class interface.</summary>
    Audio,

    /// <summary>Both, such as a webcam with a microphone.</summary>
    CameraAndAudio,
}

public static class UsbDeviceKinds
{
    /// <summary>bInterfaceClass of the USB audio class (USB-IF defined class codes).</summary>
    public const int AudioClass = 0x01;

    /// <summary>bInterfaceClass of the USB video class (USB-IF defined class codes).</summary>
    public const int VideoClass = 0x0E;

    /// <summary>bInterfaceClass of the human interface device class: keyboards, mice, touch panels.</summary>
    public const int HidClass = 0x03;

    /// <summary>
    /// True when every interface read is HID: a keyboard, mouse or touch panel. A headset or speakerphone with buttons
    /// also has a HID interface and is not one. Null otherwise, so files without such a device are unchanged.
    /// </summary>
    public static bool? HidOnly(IReadOnlyCollection<int>? classes) =>
        classes is { Count: > 0 } && classes.All(each => each == HidClass) ? true : null;

    /// <summary>
    /// The device kinds a philosophy's limits can name, as far as the system says: a camera, audio with its microphone and
    /// speaker directions, or HID. An audio device that does not say its direction is only audio.
    /// </summary>
    public static IReadOnlyList<string> Names(UsbDeviceKind? kind, AudioDirections? audio, bool? hidOnly)
    {
        var names = new List<string>();
        if (kind is UsbDeviceKind.Camera or UsbDeviceKind.CameraAndAudio)
        {
            names.Add("camera");
        }
        if (kind is UsbDeviceKind.Audio or UsbDeviceKind.CameraAndAudio)
        {
            names.Add("audio");
            if (audio?.HasFlag(AudioDirections.Input) == true)
            {
                names.Add("microphone");
            }
            if (audio?.HasFlag(AudioDirections.Output) == true)
            {
                names.Add("speaker");
            }
        }
        if (kind is UsbDeviceKind.Neither && hidOnly == true)
        {
            names.Add("hid");
        }
        return names;
    }

    /// <summary>
    /// The kind from the bInterfaceClass of every interface of the device. A composite device has several; its own
    /// device class (0x00 or 0xEF) says nothing, so only the interfaces count. Null or none read: unknown.
    /// </summary>
    public static UsbDeviceKind FromInterfaceClasses(IReadOnlyCollection<int>? classes)
    {
        if (classes is not { Count: > 0 })
        {
            return UsbDeviceKind.Unknown;
        }
        var video = classes.Contains(VideoClass);
        var audio = classes.Contains(AudioClass);
        return video && audio ? UsbDeviceKind.CameraAndAudio
            : video ? UsbDeviceKind.Camera
            : audio ? UsbDeviceKind.Audio
            : UsbDeviceKind.Neither;
    }
}
