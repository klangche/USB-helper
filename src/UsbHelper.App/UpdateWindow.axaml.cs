using Avalonia.Animation;
using UsbHelper.App.ViewModels;

namespace UsbHelper.App;

public partial class UpdateWindow : InAppDialog
{
    /// <summary>A button's new label fades in; with Reduce Motion it just changes.</summary>
    public static IPageTransition? LabelFade => MotionPolicy.Reduced ? null : new CrossFade(TimeSpan.FromMilliseconds(200));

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
