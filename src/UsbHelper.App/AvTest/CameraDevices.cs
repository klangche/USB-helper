using UsbHelper.Core.AvTest;
using UsbHelper.Detection.MacOS;

namespace UsbHelper.App.AvTest;

/// <summary>
/// The cameras of this computer with their sizes and frame rates (#872), read without opening any camera: Windows
/// through the Windows Runtime's device list and video profiles, macOS through AVFoundation. Empty where the system
/// lists none or cannot be asked.
/// </summary>
public static class CameraDevices
{
    public static async Task<IReadOnlyList<CameraDevice>> ListAsync()
    {
        try
        {
#if WINDOWS
            if (OperatingSystem.IsWindows())
            {
                return await WindowsCameras.ListAsync();
            }
#endif
            if (OperatingSystem.IsMacOS())
            {
                return await Task.Run(MacCameraReader.Read);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return [];
        }
        return [];
    }
}

#if WINDOWS
[System.Runtime.Versioning.SupportedOSPlatform("windows10.0.17763.0")]
internal static class WindowsCameras
{
    public static async Task<IReadOnlyList<CameraDevice>> ListAsync()
    {
        var found = await Windows.Devices.Enumeration.DeviceInformation.FindAllAsync(Windows.Devices.Enumeration.DeviceClass.VideoCapture);
        var cameras = new List<CameraDevice>();
        foreach (var device in found)
        {
            var modes = new List<CameraMode>();
            try
            {
                // The known profiles are read from the driver's list; the camera is not opened.
                foreach (var profile in Windows.Media.Capture.MediaCapture.FindAllVideoProfiles(device.Id))
                {
                    foreach (var description in profile.SupportedRecordMediaDescription)
                    {
                        modes.Add(new CameraMode((int)description.Width, (int)description.Height, description.FrameRate));
                    }
                }
            }
            catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or InvalidOperationException)
            {
                // No profile list for this camera: it is still listed, with no sizes.
            }
            cameras.Add(new CameraDevice(device.Name, CameraDevice.Summarize(modes)));
        }
        return cameras;
    }
}
#endif
