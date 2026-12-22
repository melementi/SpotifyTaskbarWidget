using SpotifyTaskbarWidget.Core;

namespace SpotifyTaskbarWidget.Tests;

public sealed class LyricsCacheTests : IDisposable
{
    private static readonly TrackQuery Query = new("Yellow", "Coldplay", TimeSpan.FromSeconds(267));
    private readonly string directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());

    public void Dispose()
    {
        if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
    }

    [Fact]
    public async Task Missing_entry_is_null()
    {
        Assert.Null(await new LyricsCache(directory).TryGetAsync(Query));
    }

    [Fact]
    public async Task Stored_result_round_trips()
    {
        var cache = new LyricsCache(directory);
        var stored = new LyricsResult(LyricsStatus.Synced, "[00:01.00] Line");

        await cache.PutAsync(Query, stored);

        Assert.Equal(stored, await new LyricsCache(directory).TryGetAsync(Query));
    }

    [Fact]
    public void Key_ignores_case_whitespace_and_sub_second_duration()
    {
        var other = new TrackQuery(" yellow ", "COLDPLAY", TimeSpan.FromSeconds(267.4));

        Assert.Equal(LyricsCache.KeyFor(Query), LyricsCache.KeyFor(other));
    }

    [Fact]
    public void Key_differs_for_another_track()
    {
        var other = new TrackQuery("Clocks", "Coldplay", TimeSpan.FromSeconds(267));

        Assert.NotEqual(LyricsCache.KeyFor(Query), LyricsCache.KeyFor(other));
    }

    [Fact]
    public async Task Corrupt_cache_file_is_a_miss()
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, LyricsCache.KeyFor(Query) + ".json"), "{ not json");

        Assert.Null(await new LyricsCache(directory).TryGetAsync(Query));
    }

    [Fact]
    public async Task Locked_cache_file_is_a_miss()
    {
        var cache = new LyricsCache(directory);
        await cache.PutAsync(Query, new LyricsResult(LyricsStatus.Synced, "[00:01.00] Line"));
        var file = Path.Combine(directory, LyricsCache.KeyFor(Query) + ".json");
        using var locked = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        Assert.Null(await cache.TryGetAsync(Query));
    }

    [Fact]
    public async Task Entry_written_by_an_older_version_still_loads()
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(FileFor(Query), """{"Status":0,"SyncedLyrics":"[00:01.00] Line"}""");

        var loaded = await new LyricsCache(directory).TryGetAsync(Query);

        Assert.Equal(new LyricsResult(LyricsStatus.Synced, "[00:01.00] Line"), loaded);
    }

    [Fact]
    public async Task Retry_hint_is_not_stored()
    {
        var cache = new LyricsCache(directory);

        await cache.PutAsync(Query, new LyricsResult(LyricsStatus.Synced, "x") { RetryAfter = TimeSpan.FromSeconds(9) });

        Assert.DoesNotContain("RetryAfter", File.ReadAllText(FileFor(Query)));
    }

    [Fact]
    public async Task Rewriting_an_entry_replaces_it_and_leaves_no_temp_file()
    {
        var cache = new LyricsCache(directory);
        await cache.PutAsync(Query, new LyricsResult(LyricsStatus.Synced, "old"));

        await cache.PutAsync(Query, new LyricsResult(LyricsStatus.Synced, "new"));

        Assert.Equal("new", (await cache.TryGetAsync(Query))?.SyncedLyrics);
        Assert.Equal(FileFor(Query), Assert.Single(Directory.GetFiles(directory)));
    }

    [Fact]
    public async Task Failed_write_leaves_no_temp_file()
    {
        Directory.CreateDirectory(FileFor(Query));
        var cache = new LyricsCache(directory);

        await cache.PutAsync(Query, new LyricsResult(LyricsStatus.Synced, "x"));
        await cache.Pruning;

        Assert.Empty(Directory.GetFiles(directory));
    }

    [Fact]
    public async Task Oldest_entries_are_pruned_once_the_cache_is_too_big()
    {
        Fill(2000);

        var cache = new LyricsCache(directory);
        await cache.PutAsync(Query, new LyricsResult(LyricsStatus.Synced, "x"));
        await cache.Pruning;

        Assert.Equal(1500, Directory.GetFiles(directory, "*.json").Length);
        Assert.True(File.Exists(FileFor(Query)));
        Assert.False(File.Exists(Path.Combine(directory, "500.json")));
        Assert.True(File.Exists(Path.Combine(directory, "501.json")));
    }

    [Fact]
    public async Task Cache_at_the_limit_is_left_alone()
    {
        Fill(1999);

        var cache = new LyricsCache(directory);
        await cache.PutAsync(Query, new LyricsResult(LyricsStatus.Synced, "x"));
        await cache.Pruning;

        Assert.Equal(2000, Directory.GetFiles(directory, "*.json").Length);
    }

    [Fact]
    public async Task Pruning_is_checked_only_once()
    {
        var cache = new LyricsCache(directory);
        await cache.PutAsync(Query, new LyricsResult(LyricsStatus.Synced, "x"));
        await cache.Pruning;
        Fill(2100);

        await cache.PutAsync(Query, new LyricsResult(LyricsStatus.Synced, "y"));
        await cache.Pruning;

        Assert.Equal(2101, Directory.GetFiles(directory, "*.json").Length);
    }

    private string FileFor(TrackQuery query) => Path.Combine(directory, LyricsCache.KeyFor(query) + ".json");

    // File i is older the smaller i is.
    private void Fill(int count)
    {
        Directory.CreateDirectory(directory);
        var start = DateTime.UtcNow.AddDays(-1);
        for (var i = 0; i < count; i++)
        {
            var file = Path.Combine(directory, $"{i}.json");
            File.WriteAllText(file, "{}");
            File.SetLastWriteTimeUtc(file, start.AddSeconds(i));
        }
    }
}
