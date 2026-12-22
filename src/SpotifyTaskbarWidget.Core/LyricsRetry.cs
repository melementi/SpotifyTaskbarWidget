namespace SpotifyTaskbarWidget.Core;

public static class LyricsRetry
{
    private static readonly TimeSpan[] Schedule =
        [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(60)];

    internal static readonly TimeSpan Longest = TimeSpan.FromMinutes(10);

    /// <summary>How long to wait before retry number <paramref name="attempt"/> (from 0); null means give up.</summary>
    public static TimeSpan? DelayFor(int attempt, TimeSpan? retryAfter)
    {
        if (attempt < 0 || attempt >= Schedule.Length) return null;

        var delay = Schedule[attempt];
        if (retryAfter is not { } asked || asked <= delay) return delay;
        return asked < Longest ? asked : Longest;
    }
}
