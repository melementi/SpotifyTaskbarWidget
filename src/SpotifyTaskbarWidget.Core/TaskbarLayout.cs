namespace SpotifyTaskbarWidget.Core;

/// <summary>Decides, in screen pixels, where the widget goes and whether the taskbar can be seen there.</summary>
public static class TaskbarLayout
{
    private const int Margin = 12;
    private const int MinWidth = 200;

    /// <summary>The space for the widget left of the Start button, or null when it is too narrow.</summary>
    /// <param name="startLeft">Left edge of the Start button, or null when it cannot be found.</param>
    public static ScreenRect? Place(ScreenRect bar, int? startLeft, double scale, int maxWidth)
    {
        var margin = (int)(Margin * scale);
        var left = bar.Left + margin;
        var width = (int)(maxWidth * scale);
        if (startLeft is { } start) width = Math.Min(width, start - left - margin);
        return width >= (int)(MinWidth * scale) ? new ScreenRect(left, bar.Top, left + width, bar.Bottom) : null;
    }

    /// <summary>Whether at least half of the bar is on the monitor; an auto-hidden one has slid off it.</summary>
    public static bool MostlyOn(ScreenRect bar, ScreenRect monitor)
    {
        if (bar.Width <= 0 || bar.Height <= 0) return false;
        long width = Math.Min(bar.Right, monitor.Right) - Math.Max(bar.Left, monitor.Left);
        long height = Math.Min(bar.Bottom, monitor.Bottom) - Math.Max(bar.Top, monitor.Top);
        return width > 0 && height > 0 && width * height * 2 >= (long)bar.Width * bar.Height;
    }

    /// <summary>Whether the bar overlaps the monitor or lies against its edge, where auto-hide leaves it.</summary>
    public static bool Touches(ScreenRect bar, ScreenRect monitor) =>
        bar.Left <= monitor.Right && bar.Right >= monitor.Left && bar.Top <= monitor.Bottom && bar.Bottom >= monitor.Top;

    public static bool Covers(ScreenRect window, ScreenRect monitor) =>
        window.Left <= monitor.Left && window.Top <= monitor.Top && window.Right >= monitor.Right && window.Bottom >= monitor.Bottom;
}
