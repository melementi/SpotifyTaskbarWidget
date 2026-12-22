namespace SpotifyTaskbarWidget.Core;

/// <summary>Spaces out updates without ever dropping the last one of a burst. All times are in milliseconds.</summary>
public static class UpdateThrottle
{
    /// <summary>When the next update should run, or null when the one already due is soon enough.</summary>
    public static long? Reschedule(long? due, long lastUpdate, long now, long interval)
    {
        var next = Math.Max(now, lastUpdate + interval);
        return due <= next ? null : next;
    }
}
