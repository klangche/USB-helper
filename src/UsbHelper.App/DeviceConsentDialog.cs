using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using UsbHelper.App.Resources;

namespace UsbHelper.App;

/// <summary>Asks before the app first opens a camera or a microphone, where the system does not ask itself.</summary>
public sealed class DeviceConsentDialog : InAppDialog
{
    private DeviceConsentDialog(bool camera)
    {
        Title = camera ? Strings.ConsentCameraTitle : Strings.ConsentMicrophoneTitle;
        Width = 420;
        var allow = new Button { Content = Strings.ConsentAllow, IsDefault = true };
        var refuse = new Button { Content = Strings.ConsentRefuse, IsCancel = true };
        allow.Click += (_, _) => Close(true);
        refuse.Click += (_, _) => Close(false);
        Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 12,
            Children =
            {
                new TextBlock { Text = camera ? Strings.ConsentCameraText : Strings.ConsentMicrophoneText, TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Children = { refuse, allow },
                },
            },
        };
    }

    /// <summary>Shows the question over <paramref name="owner"/>; true only for Allow.</summary>
    public static Task<bool> Ask(Visual owner, bool camera) => new DeviceConsentDialog(camera).ShowDialog<bool>(owner);
}
