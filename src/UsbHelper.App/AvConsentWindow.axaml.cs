using Avalonia.Interactivity;
using UsbHelper.App.Resources;

namespace UsbHelper.App;

/// <summary>Asks whether the Tests tab may open a camera, microphone or the sound the computer plays (#959). The result is true for Allow.</summary>
public partial class AvConsentWindow : InAppDialog
{
    public AvConsentWindow()
        : this("camera")
    {
    }

    public AvConsentWindow(string kind)
    {
        InitializeComponent();
        Question.Text = kind switch
        {
            "microphone" => Strings.AvConsentMicrophone,
            "speaker" => Strings.AvConsentSpeaker,
            _ => Strings.AvConsentCamera,
        };
    }

    private void AllowClick(object? sender, RoutedEventArgs e) => Close(true);

    private void DenyClick(object? sender, RoutedEventArgs e) => Close(false);
}
