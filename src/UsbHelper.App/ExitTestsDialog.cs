using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using UsbHelper.App.Resources;
using UsbHelper.App.ViewModels;

namespace UsbHelper.App;

/// <summary>Asked before anything that would stop a running Duration test: stay, or exit and stop it.</summary>
public sealed class ExitTestsDialog : InAppDialog
{
    private ExitTestsDialog(TestsViewModel tests)
    {
        Title = Strings.ExitTestsTitle;
        Width = 420;
        ClosesOnClickOutside = true;
        var left = new TextBlock { TextWrapping = Avalonia.Media.TextWrapping.Wrap, FontFeatures = Avalonia.Media.FontFeatureCollection.Parse("+tnum") };
        var stay = new Button { Content = Strings.ExitTestsStay, IsDefault = true, IsCancel = true };
        var exit = new Button { Content = Strings.ExitTestsExit };
        stay.Click += (_, _) => Close(false);
        exit.Click += (_, _) => Close(true);
        Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 8,
            Children =
            {
                new TextBlock { Text = Strings.ExitTestsText, TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                left,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Children = { stay, exit }, // Stay first: it has the focus, so Enter stops nothing.
                },
            },
        };
        ShowTimeLeft(this, left, tests);
    }

    /// <summary>
    /// Keeps <paramref name="line"/> at the time left of the run, empty without an end time, for as long as
    /// <paramref name="dialog"/> is open. A run that ends by itself closes the question: there is nothing left to stop.
    /// </summary>
    internal static void ShowTimeLeft(InAppDialog dialog, TextBlock line, TestsViewModel tests)
    {
        void Read()
        {
            line.Text = tests.TimeLeft.Length == 0 ? "" : string.Format(Strings.ExitTestsTimeLeft, tests.TimeLeft);
            line.IsVisible = line.Text.Length > 0;
        }
        void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(TestsViewModel.TimeLeft))
            {
                Read();
            }
            else if (e.PropertyName == nameof(TestsViewModel.IsRunning) && !tests.IsRunning && dialog is ExitTestsDialog)
            {
                dialog.Close();
            }
        }
        Read();
        tests.PropertyChanged += Changed;
        dialog.Closed += (_, _) => tests.PropertyChanged -= Changed;
    }

    /// <summary>Shows the question over <paramref name="owner"/>; true when the person chose to stop the test.</summary>
    public static async Task<bool> Ask(Visual owner, TestsViewModel tests) => await new ExitTestsDialog(tests).ShowDialog<bool?>(owner) == true;
}
