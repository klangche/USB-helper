using Avalonia.Controls;
using UsbHelper.App.ViewModels;

namespace UsbHelper.App;

/// <summary>The new design's shell (side track): sidebar, header, tabs and live line around the shared tree and results.</summary>
public partial class DesignShell : UserControl
{
    public DesignShell()
    {
        InitializeComponent();
        MenuBar.IsVisible = !OperatingSystem.IsMacOS();
        // Settings and About are the existing dialogs' content, shown in a tab instead of over the window.
        DataContextChanged += (_, _) =>
        {
            if (DataContext is MainViewModel viewModel)
            {
                SettingsHost.Content = new SettingsWindow
                {
                    DataContext = viewModel.Settings,
                    Unlock = viewModel.Unlock,
                    TestPhilosophyFile = viewModel.TestPhilosophyFile,
                    CompareSetupFile = viewModel.CompareSetupFile,
                    Width = 640,
                };
                AboutHost.Content = new AboutWindow
                {
                    DataContext = new AboutViewModel { Database = viewModel.DatabaseVersion, DatabaseDetail = viewModel.DatabaseMarkerDetail },
                    Width = 460,
                };
            }
        };
    }

    // The overview is drawn from the current tree each time its tab opens.
    private void TabChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (e.Source == Tabs && Tabs.SelectedIndex == 1 && DataContext is MainViewModel { Roots.Count: > 0 } viewModel)
        {
            OverviewHost.Show(viewModel.Overview(), viewModel.Settings.OverviewLayout);
        }
    }
}
