using UsbHelper.App.ViewModels;

namespace UsbHelper.App;

/// <summary>The Tests window (#715): not modal, so the app stays in use while the tests run; the tests run on when it closes.</summary>
public partial class TestsWindow : InAppDialog
{
    public TestsWindow()
    {
        InitializeComponent();
    }

    public TestsWindow(TestsViewModel viewModel) : this()
    {
        DataContext = viewModel;
    }
}
