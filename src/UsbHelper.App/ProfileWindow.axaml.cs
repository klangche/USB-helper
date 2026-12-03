using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;

namespace UsbHelper.App;

/// <summary>Report this machine: shows this computer's profile, already copied, with Copy and Close.</summary>
public partial class ProfileWindow : Window
{
    public ProfileWindow()
    {
        InitializeComponent();
    }

    public string Yaml
    {
        get => YamlBox.Text ?? "";
        set => YamlBox.Text = value;
    }

    private void CopyClick(object? sender, RoutedEventArgs e) => _ = Clipboard?.SetTextAsync(Yaml);

    private void CloseClick(object? sender, RoutedEventArgs e) => Close();
}
