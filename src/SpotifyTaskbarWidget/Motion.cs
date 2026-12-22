using System.Windows;
using System.Windows.Media.Animation;

namespace SpotifyTaskbarWidget;

internal static class Motion
{
    private const int FramesPerSecond = 30;
    private static readonly IEasingFunction Easing = CreateEasing();

    public static void To(IAnimatable target, DependencyProperty property, double value, int milliseconds, Action? finished = null)
    {
        // Already there or on the way.
        if ((double)target.GetAnimationBaseValue(property) == value)
        {
            finished?.Invoke();
            return;
        }

        var element = (DependencyObject)target;
        var from = (double)element.GetValue(property);
        // The real value changes at once and the animation only plays on top of it, then lets go:
        // a clock that holds the end value would stay alive for as long as the widget runs.
        element.SetValue(property, value);
        Play(target, property, from, value, milliseconds, finished);
    }

    public static void Play(IAnimatable target, DependencyProperty property, double from, double to, int milliseconds, Action? finished = null)
    {
        if (!SystemParameters.ClientAreaAnimation || milliseconds == 0)
        {
            target.BeginAnimation(property, null);
            finished?.Invoke();
            return;
        }

        var animation = new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(milliseconds), FillBehavior.Stop)
        {
            EasingFunction = Easing,
        };
        Timeline.SetDesiredFrameRate(animation, FramesPerSecond);
        if (finished is not null) animation.Completed += (_, _) => finished();
        target.BeginAnimation(property, animation);
    }

    private static CubicEase CreateEasing()
    {
        var easing = new CubicEase { EasingMode = EasingMode.EaseOut };
        easing.Freeze();
        return easing;
    }
}
