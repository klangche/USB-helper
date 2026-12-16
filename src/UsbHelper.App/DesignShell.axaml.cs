using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using UsbHelper.App.ViewModels;

namespace UsbHelper.App;

/// <summary>The new design's shell (side track): sidebar, header, tabs and live line around the shared tree and results.</summary>
public partial class DesignShell : UserControl
{
    public DesignShell()
    {
        InitializeComponent();
        MenuBar.IsVisible = !OperatingSystem.IsMacOS();
        // Refresh: F5 is bound by the main window; this adds Cmd+R on macOS and Ctrl+R on Windows (shown on the button).
        var refreshKey = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
        RefreshKeys.Text = OperatingSystem.IsMacOS() ? "F5 · ⌘R" : "F5 · Ctrl+R";
        KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.R, refreshKey), Command = new RelayCommand(() => (DataContext as MainViewModel)?.RefreshCommand.Execute(null)) });
        // Settings and About are the existing dialogs' content, shown in a tab instead of over the window.
        DataContextChanged += (_, _) =>
        {
            if (DataContext is MainViewModel viewModel)
            {
                var settingsPage = new SettingsWindow
                {
                    DataContext = viewModel.Settings,
                    Unlock = viewModel.Unlock,
                    TestPhilosophyFile = viewModel.TestPhilosophyFile,
                    CompareSetupFile = viewModel.CompareSetupFile,
                    Width = 640,
                };
                HideCloseButtons(settingsPage);
                SettingsHost.Content = settingsPage;
                var aboutPage = new AboutWindow
                {
                    DataContext = new AboutViewModel { Database = viewModel.DatabaseVersion, DatabaseDetail = viewModel.DatabaseMarkerDetail },
                    Width = 460,
                };
                HideCloseButtons(aboutPage);
                AboutHost.Content = aboutPage;
            }
        };
    }

    // A tab has no dialog to close: the dialogs' Close and Cancel buttons are hidden here.
    private static void HideCloseButtons(Control page) =>
        page.Loaded += (_, _) =>
        {
            foreach (var button in page.GetVisualDescendants().OfType<Button>().Where(button => button.IsCancel))
            {
                button.IsVisible = false;
            }
        };

    // The overview is drawn from the current tree each time its tab opens.
    private void TabChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (e.Source == Tabs && Tabs.SelectedIndex == 1 && DataContext is MainViewModel { Roots.Count: > 0 } viewModel)
        {
            OverviewHost.Show(viewModel.Overview(), viewModel.Settings.OverviewLayout);
        }
    }
}
