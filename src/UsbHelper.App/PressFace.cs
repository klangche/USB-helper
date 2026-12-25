using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Metadata;
using Avalonia.Styling;

namespace UsbHelper.App;

/// <summary>Gives the app's own buttons the template in <see cref="Template"/>. A button inside another control's template
/// (an expander's header, a time picker) keeps that control's look: XAML selectors cannot say "has no templated parent".</summary>
public sealed class PressFace : Styles
{
    private IControlTemplate? template;

    [Content]
    public IControlTemplate? Template
    {
        get => template;
        set
        {
            template = value;
            Clear();
            foreach (var kind in new[] { typeof(Button), typeof(ToggleButton), typeof(HyperlinkButton) })
            {
                var style = new Style(x => x.OfType(kind).PropertyEquals(StyledElement.TemplatedParentProperty, null));
                style.Setters.Add(new Setter(TemplatedControl.TemplateProperty, value));
                Add(style);
            }
        }
    }
}
