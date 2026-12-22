using System.Windows;
using System.Windows.Media;

namespace SpotifyTaskbarWidget;

// Draws both bars itself: moving the fill then repaints one thin strip and never runs a layout pass.
internal sealed class ProgressLine : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = Register(nameof(Value), typeof(double), 0.0);
    public static readonly DependencyProperty TrackProperty = Register(nameof(Track), typeof(Brush), null);
    public static readonly DependencyProperty FillProperty = Register(nameof(Fill), typeof(Brush), null);

    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public Brush? Track
    {
        get => (Brush?)GetValue(TrackProperty);
        set => SetValue(TrackProperty, value);
    }

    public Brush? Fill
    {
        get => (Brush?)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    protected override void OnRender(DrawingContext drawing)
    {
        var radius = ActualHeight / 2;
        drawing.DrawRoundedRectangle(Track, null, new Rect(RenderSize), radius, radius);
        if (Value <= 0) return;

        // Never narrower than a dot, or the first seconds of a song would show a sliver instead of a round cap.
        var width = Math.Max(ActualHeight, ActualWidth * Math.Min(Value, 1));
        drawing.DrawRoundedRectangle(Fill, null, new Rect(0, 0, width, ActualHeight), radius, radius);
    }

    private static DependencyProperty Register(string name, Type type, object? initial) => DependencyProperty.Register(
        name, type, typeof(ProgressLine), new FrameworkPropertyMetadata(initial, FrameworkPropertyMetadataOptions.AffectsRender));
}
