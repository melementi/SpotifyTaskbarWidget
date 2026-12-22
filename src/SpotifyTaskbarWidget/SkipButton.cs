using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace SpotifyTaskbarWidget;

// Previous and next. The template only holds the shapes; the states are here because template storyboards
// would ignore the Windows "animation effects" setting and keep their clocks after they finish.
[TemplatePart(Name = "Plate", Type = typeof(UIElement))]
[TemplatePart(Name = "Glyph", Type = typeof(UIElement))]
internal sealed class SkipButton : Button
{
    public static readonly DependencyProperty GlyphProperty =
        DependencyProperty.Register(nameof(Glyph), typeof(Geometry), typeof(SkipButton));

    private readonly ScaleTransform scale = new();
    private UIElement? plate;
    private UIElement? glyph;

    public SkipButton()
    {
        IsEnabledChanged += (_, _) => Refresh();
        // Hiding the widget under the mouse raises no MouseLeave until it is shown again.
        IsVisibleChanged += (_, _) => Refresh();
    }

    public Geometry? Glyph
    {
        get => (Geometry?)GetValue(GlyphProperty);
        set => SetValue(GlyphProperty, value);
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        plate = (UIElement)GetTemplateChild("Plate");
        glyph = (UIElement)GetTemplateChild("Glyph");
        glyph.RenderTransform = scale;
        Refresh();
    }

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        Refresh();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        Refresh();
    }

    protected override void OnIsPressedChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnIsPressedChanged(e);
        Refresh();
    }

    private void Refresh()
    {
        if (plate is null || glyph is null) return;

        var hover = IsEnabled && IsVisible && IsMouseOver;
        var pressed = hover && IsPressed;
        var duration = !IsVisible ? 0 : hover ? 90 : 160;
        Motion.To(plate, OpacityProperty, pressed ? 1 : hover ? 0.6 : 0, duration);
        Motion.To(glyph, OpacityProperty, !IsEnabled ? 0.3 : hover ? 1 : 0.75, duration);
        Motion.To(scale, ScaleTransform.ScaleXProperty, pressed ? 0.9 : 1, duration);
        Motion.To(scale, ScaleTransform.ScaleYProperty, pressed ? 0.9 : 1, duration);
    }
}
