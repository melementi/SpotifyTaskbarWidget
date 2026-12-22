using System.Net;
using SpotifyTaskbarWidget.Core;

namespace SpotifyTaskbarWidget.Tests;

public sealed class LyricsProviderTests : IDisposable
{
    private const string Hit = """{"duration":267.0,"instrumental":false,"syncedLyrics":"[00:01.00] Line"}""";
    private static readonly TrackQuery Query = new("Yellow", "Coldplay", TimeSpan.FromSeconds(267));
    private readonly string directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());

    public void Dispose()
    {
        if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
    }

    private (LyricsProvider Provider, FakeHandler Handler) Create(Func<string, HttpResponseMessage> respond, TimeProvider? time = null)
    {
        var handler = new FakeHandler(respond);
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://lrclib.net/") };
        return (new LyricsProvider(new LyricsCache(directory), new LrclibClient(http), time), handler);
    }

    [Fact]
    public async Task Fetched_lyrics_are_served_from_disk_afterwards()
    {
        var (first, _) = Create(_ => FakeHandler.Json(Hit));
        await first.GetAsync(Query, CancellationToken.None);

        var (second, handler) = Create(_ => throw new HttpRequestException("offline"));
        var result = await second.GetAsync(Query, CancellationToken.None);

        Assert.Equal(LyricsStatus.Synced, result.Status);
        Assert.Equal("[00:01.00] Line", result.SyncedLyrics);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task A_throttled_song_holds_back_the_next_ones_too()
    {
        var time = new ManualTime();
        var (provider, handler) = Create(_ =>
        {
            var response = FakeHandler.Json("{}", HttpStatusCode.TooManyRequests);
            response.Headers.RetryAfter = new(TimeSpan.FromSeconds(120));
            return response;
        }, time);
        await provider.GetAsync(Query, CancellationToken.None);

        var held = await provider.GetAsync(Query with { Title = "Clocks" }, CancellationToken.None);
        Assert.Equal(LyricsStatus.Unavailable, held.Status);
        Assert.Equal(TimeSpan.FromSeconds(120), held.RetryAfter);
        Assert.Single(handler.Requests);

        time.Now += TimeSpan.FromSeconds(121);
        await provider.GetAsync(Query with { Title = "Clocks" }, CancellationToken.None);
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task Cache_write_failure_still_returns_fetched_lyrics()
    {
        File.WriteAllText(directory, "a file where the cache folder should be");
        try
        {
            var (provider, _) = Create(_ => FakeHandler.Json(Hit));

            var result = await provider.GetAsync(Query, CancellationToken.None);

            Assert.Equal(LyricsStatus.Synced, result.Status);
        }
        finally
        {
            File.Delete(directory);
        }
    }

    [Fact]
    public async Task Not_found_is_remembered_without_new_requests()
    {
        var (provider, handler) = Create(url => url.StartsWith("/api/get")
            ? FakeHandler.Json("{}", HttpStatusCode.NotFound)
            : FakeHandler.Json("[]"));

        await provider.GetAsync(Query, CancellationToken.None);
        var requestsAfterFirst = handler.Requests.Count;
        var result = await provider.GetAsync(Query, CancellationToken.None);

        Assert.Equal(LyricsStatus.NotFound, result.Status);
        Assert.Equal(requestsAfterFirst, handler.Requests.Count);
    }

    [Fact]
    public async Task Unavailable_is_retried_on_the_next_call()
    {
        var online = false;
        var (provider, _) = Create(_ => online ? FakeHandler.Json(Hit) : throw new HttpRequestException("offline"));

        var failed = await provider.GetAsync(Query, CancellationToken.None);
        online = true;
        var recovered = await provider.GetAsync(Query, CancellationToken.None);

        Assert.Equal(LyricsStatus.Unavailable, failed.Status);
        Assert.Equal(LyricsStatus.Synced, recovered.Status);
    }

    [Fact]
    public async Task Lyrics_guessed_without_a_duration_are_not_cached()
    {
        var unknownLength = Query with { Duration = TimeSpan.Zero };
        var (provider, handler) = Create(_ => FakeHandler.Json($"[{Hit}]"));

        var first = await provider.GetAsync(unknownLength, CancellationToken.None);
        var requestsAfterFirst = handler.Requests.Count;
        await provider.GetAsync(unknownLength, CancellationToken.None);

        Assert.Equal(LyricsStatus.Synced, first.Status);
        Assert.False(Directory.Exists(directory) && Directory.EnumerateFiles(directory).Any());
        Assert.True(handler.Requests.Count > requestsAfterFirst);
    }

    private sealed class ManualTime : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static HttpResponseMessage Nothing(string url) => url.StartsWith("/api/get")
        ? FakeHandler.Json("{}", HttpStatusCode.NotFound)
        : FakeHandler.Json("[]");

    [Theory]
    [InlineData(59, false)]
    [InlineData(61, true)]
    public async Task Not_found_is_asked_again_after_an_hour(int minutes, bool asksAgain)
    {
        var time = new ManualTime();
        var (provider, handler) = Create(Nothing, time);
        await provider.GetAsync(Query, CancellationToken.None);
        var before = handler.Requests.Count;

        time.Now += TimeSpan.FromMinutes(minutes);
        await provider.GetAsync(Query, CancellationToken.None);

        Assert.Equal(asksAgain, handler.Requests.Count > before);
    }

    [Fact]
    public async Task Not_found_memory_is_bounded_and_drops_the_oldest()
    {
        var time = new ManualTime();
        var (provider, handler) = Create(Nothing, time);
        for (var i = 0; i <= LyricsProvider.NotFoundLimit; i++)
        {
            time.Now += TimeSpan.FromMilliseconds(1);
            await provider.GetAsync(Query with { Title = $"Song {i}" }, CancellationToken.None);
        }
        var before = handler.Requests.Count;

        await provider.GetAsync(Query with { Title = $"Song {LyricsProvider.NotFoundLimit}" }, CancellationToken.None);
        Assert.Equal(before, handler.Requests.Count);

        await provider.GetAsync(Query with { Title = "Song 0" }, CancellationToken.None);
        Assert.True(handler.Requests.Count > before);
    }
}
