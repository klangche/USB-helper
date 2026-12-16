using Avalonia.Controls;
using Avalonia.Input;
using UsbHelper.App.ViewModels;

namespace UsbHelper.App;

/// <summary>The new design's shell (side track): sidebar, header, tabs and live line around the shared tree and results.</summary>
public partial class DesignShell : UserControl
{
    public DesignShell()
    {
        InitializeComponent();
        MenuBar.IsVisible = !OperatingSystem.IsMacOS();
        Nav.AddHandler(PointerPressedEvent, NavPressed, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        // Refresh: F5 is bound by the main window; this adds Cmd+R on macOS and Ctrl+R on Windows (shown on the button).
        var refreshKey = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
        RefreshKeys.Text = OperatingSystem.IsMacOS() ? "F5 · ⌘R" : "F5 · Ctrl+R";
        KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.R, refreshKey), Command = new RelayCommand(() => (DataContext as MainViewModel)?.RefreshCommand.Execute(null)) });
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

    private byte[]? treeShot;
    private ExportOptions? exportOptions;

    // The window as it looks on the Tree tab, taken when the sidebar is clicked there, so an export's screenshot shows the tree.
    private void NavPressed(object? sender, PointerPressedEventArgs e)
    {
        if (Tabs.SelectedIndex == 0 && TopLevel.GetTopLevel(this) is MainWindow window)
        {
            treeShot = window.TakeScreenshot();
        }
    }

    // The Export tab: the export choices inline, instead of a popup. A new set of choices each time it opens.
    private void ShowExport(MainViewModel viewModel, MainWindow window)
    {
        exportOptions?.Close();
        var options = exportOptions = new ExportOptions(viewModel);
        var form = new ExportWindow { DataContext = options };
        ExportHost.Content = form;
        form.Chosen += async action =>
        {
            if (action is { } chosen)
            {
                await window.RunExport(viewModel, options, chosen, treeShot ?? window.TakeScreenshot());
                ExportResultLine.Text = window.ExportResultText;
            }
            else
            {
                Tabs.SelectedIndex = 0;
            }
        };
    }

    // The overview is drawn from the current tree each time its tab opens.
    private void TabChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (e.Source == Tabs && Tabs.SelectedIndex == 4 && DataContext is MainViewModel exporting && TopLevel.GetTopLevel(this) is MainWindow exportWindow)
        {
            ShowExport(exporting, exportWindow);
        }
        if (e.Source == Tabs && Tabs.SelectedIndex == 1 && DataContext is MainViewModel { Roots.Count: > 0 } viewModel)
        {
            OverviewHost.Show(viewModel.Overview(), viewModel.Settings.OverviewLayout);
        }
    }
}
