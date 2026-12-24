using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Data;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace UsbHelper.App;

/// <summary>
/// Avalonia draws the content of a box with a shadow at the wrong size when a picture is rendered at a scale other than 1
/// (#1132), so the shadows are left out while such a picture is drawn.
/// </summary>
internal static class Shadows
{
    /// <summary>
    /// Takes every shadow under <paramref name="root"/> away until the result is disposed. It overrides at animation priority,
    /// so a shadow from a style stays the style's: it still follows light and dark afterwards, and no transition runs.
    /// </summary>
    public static IDisposable LeaveOut(Visual root)
    {
        var overrides = new List<IDisposable?>();
        foreach (var visual in root.GetSelfAndVisualDescendants().ToList())
        {
            if (visual is Border { BoxShadow.Count: > 0 } border)
            {
                overrides.Add(border.SetValue(Border.BoxShadowProperty, default(BoxShadows), BindingPriority.Animation));
            }
            else if (visual is ContentPresenter { BoxShadow.Count: > 0 } presenter)
            {
                overrides.Add(presenter.SetValue(ContentPresenter.BoxShadowProperty, default(BoxShadows), BindingPriority.Animation));
            }
        }
        return new Restore(overrides);
    }

    private sealed class Restore(List<IDisposable?> overrides) : IDisposable
    {
        public void Dispose() => overrides.ForEach(each => each?.Dispose());
    }
}
