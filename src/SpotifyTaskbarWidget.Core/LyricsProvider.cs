namespace SpotifyTaskbarWidget.Core;

public sealed class LyricsProvider(LyricsCache cache, LrclibClient client, TimeProvider? time = null)
{
    internal const int NotFoundLimit = 500;
    // LRCLIB gains lyrics all the time, so a miss is not final.
    private static readonly TimeSpan NotFoundLifetime = TimeSpan.FromHours(1);

    private readonly TimeProvider time = time ?? TimeProvider.System;
    private readonly Dictionary<string, DateTimeOffset> notFound = [];
    private DateTimeOffset blockedUntil;

    public async Task<LyricsResult> GetAsync(TrackQuery query, CancellationToken ct)
    {
        if (await cache.TryGetAsync(query, ct) is { } cached) return cached;

        var key = LyricsCache.KeyFor(query);
        if (notFound.TryGetValue(key, out var since) && time.GetUtcNow() - since < NotFoundLifetime)
            return new LyricsResult(LyricsStatus.NotFound);

        // LRCLIB's request to wait is about all songs, not just the one it answered.
        var blocked = blockedUntil - time.GetUtcNow();
        if (blocked > TimeSpan.Zero) return new LyricsResult(LyricsStatus.Unavailable) { RetryAfter = blocked };

        var result = await client.FetchAsync(query, ct);
        if (result.RetryAfter is { } wait)
            blockedUntil = time.GetUtcNow() + (wait < LyricsRetry.Longest ? wait : LyricsRetry.Longest);
        // Without a duration the search cannot tell versions of a song apart, so its pick is a guess
        // that must not be kept for good.
        var reliable = query.Duration > TimeSpan.Zero;
        if (result.Status is LyricsStatus.Synced or LyricsStatus.Instrumental)
        {
            if (reliable) await cache.PutAsync(query, result);
        }
        else if (result.Status == LyricsStatus.NotFound)
        {
            Remember(key);
        }
        return result;
    }

    private void Remember(string key)
    {
        if (notFound.Count >= NotFoundLimit && !notFound.ContainsKey(key))
            notFound.Remove(notFound.MinBy(entry => entry.Value).Key);
        notFound[key] = time.GetUtcNow();
    }
}
