namespace UsbHelper.App;

/// <summary>
/// The visual overview (#694) as a popup, holding <see cref="OverviewView"/>: the USB tree by tier in one of three layouts,
/// in the theme's colours. A click beside it closes it.
/// </summary>
public partial class OverviewWindow : InAppDialog
{
    public OverviewWindow()
    {
        InitializeComponent();
    }
}
