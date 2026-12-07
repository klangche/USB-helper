using UsbHelper.App.ViewModels;

namespace UsbHelper.App;

public partial class UpdateWindow : InAppDialog
{
    public UpdateWindow()
    {
        InitializeComponent();
        // While an update downloads, closing the popup cancels the download (#489) and the popup stays to say so; the
        // app's own shutdown, once the installer runs, still closes it. Closing it otherwise is Skip (see MainWindow.ShowUpdate).
        Closing += (_, e) =>
        {
            if (!e.IsProgrammatic && DataContext is UpdateViewModel { IsOffered: true, IsBusy: true } update)
            {
                e.Cancel = true;
                update.Cancel.Execute(null);
            }
        };
    }
}
