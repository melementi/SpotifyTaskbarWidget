using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using SpotifyTaskbarWidget.Core;

namespace SpotifyTaskbarWidget.Tests;

public class LrclibClientTests
{
    private static readonly TrackQuery Query = new("Yellow", "Coldplay", TimeSpan.FromSeconds(267));

    private static HttpResponseMessage NotFound => FakeHandler.Json("{}", HttpStatusCode.NotFound);

    private static string Track(double duration, string? synced, bool instrumental = false) =>
        JsonSerializer.Serialize(new { duration, instrumental, syncedLyrics = synced });

    private static (LrclibClient Client, FakeHandler Handler) Create(Func<string, HttpResponseMessage> respond)
    {
        var handler = new FakeHandler(respond);
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://lrclib.net/") };
        return (new LrclibClient(http), handler);
    }

    [Fact]
    public async Task Exact_match_returns_synced_lyrics_in_one_request()
    {
        var (client, handler) = Create(_ => FakeHandler.Json(Track(267, "[00:01.00] First line")));

        var result = await client.FetchAsync(Query, CancellationToken.None);

        Assert.Equal(LyricsStatus.Synced, result.Status);
        Assert.Equal("[00:01.00] First line", result.SyncedLyrics);
        Assert.Equal("/api/get?track_name=Yellow&artist_name=Coldplay&duration=267", Assert.Single(handler.Requests));
    }

    [Fact]
    public async Task Missing_exact_match_falls_back_to_search_and_picks_closest_duration()
    {
        var (client, handler) = Create(url => url.StartsWith("/api/get")
            ? NotFound
            : FakeHandler.Json($"[{Track(300, "[00:01.00] Far")},{Track(269, "[00:01.00] Near")},{Track(267, null)}]"));

        var result = await client.FetchAsync(Query, CancellationToken.None);

        Assert.Equal(LyricsStatus.Synced, result.Status);
        Assert.Equal("[00:01.00] Near", result.SyncedLyrics);
        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal("/api/search?track_name=Yellow&artist_name=Coldplay", handler.Requests[1]);
    }

    [Fact]
    public async Task Exact_lookup_rejected_as_bad_request_falls_back_to_search()
    {
        var episode = new TrackQuery("Long Episode", "", TimeSpan.FromHours(2));
        var (client, handler) = Create(url => url.StartsWith("/api/get")
            ? FakeHandler.Json("{}", HttpStatusCode.BadRequest)
            : FakeHandler.Json("[]"));

        var result = await client.FetchAsync(episode, CancellationToken.None);

        Assert.Equal(LyricsStatus.NotFound, result.Status);
        Assert.StartsWith("/api/search", handler.Requests[1]);
    }

    [Fact]
    public async Task Search_prefers_the_closest_duration_over_the_first_in_tolerance()
    {
        var query = new TrackQuery("Yellow", "Coldplay", TimeSpan.FromSeconds(268));
        var (client, _) = Create(url => url.StartsWith("/api/get")
            ? NotFound
            : FakeHandler.Json($"[{Track(265, "[00:01.00] Edge")},{Track(269, "[00:01.00] Closest")}]"));

        var result = await client.FetchAsync(query, CancellationToken.None);

        Assert.Equal("[00:01.00] Closest", result.SyncedLyrics);
    }

    [Fact]
    public async Task Search_results_outside_three_seconds_are_rejected()
    {
        var (client, handler) = Create(url => url.StartsWith("/api/get")
            ? NotFound
            : FakeHandler.Json($"[{Track(300, "[00:01.00] Far")}]"));

        var result = await client.FetchAsync(Query, CancellationToken.None);

        Assert.Equal(LyricsStatus.NotFound, result.Status);
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task Retries_search_with_cleaned_title_and_primary_artist()
    {
        var query = new TrackQuery("Yellow - Remastered 2011", "Coldplay, Someone", TimeSpan.FromSeconds(267));
        var (client, handler) = Create(url =>
            url.StartsWith("/api/get") ? NotFound
            : url.Contains("Remastered") ? FakeHandler.Json("[]")
            : FakeHandler.Json($"[{Track(267, "[00:01.00] Found")}]"));

        var result = await client.FetchAsync(query, CancellationToken.None);

        Assert.Equal(LyricsStatus.Synced, result.Status);
        Assert.Equal(3, handler.Requests.Count);
        Assert.Equal("/api/search?track_name=Yellow&artist_name=Coldplay", handler.Requests[2]);
    }

    [Fact]
    public async Task Instrumental_track_is_reported_as_instrumental()
    {
        var (client, _) = Create(_ => FakeHandler.Json(Track(267, null, instrumental: true)));

        var result = await client.FetchAsync(Query, CancellationToken.None);

        Assert.Equal(LyricsStatus.Instrumental, result.Status);
    }

    [Fact]
    public async Task Exact_match_with_plain_lyrics_only_falls_back_to_search()
    {
        var (client, handler) = Create(url => url.StartsWith("/api/get")
            ? FakeHandler.Json(Track(267, null))
            : FakeHandler.Json($"[{Track(267, "[00:01.00] Synced")}]"));

        var result = await client.FetchAsync(Query, CancellationToken.None);

        Assert.Equal(LyricsStatus.Synced, result.Status);
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task Server_error_is_unavailable()
    {
        var (client, _) = Create(_ => new HttpResponseMessage(HttpStatusCode.InternalServerError));

        var result = await client.FetchAsync(Query, CancellationToken.None);

        Assert.Equal(LyricsStatus.Unavailable, result.Status);
    }

    [Fact]
    public async Task Network_failure_is_unavailable()
    {
        var (client, _) = Create(_ => throw new HttpRequestException("offline"));

        var result = await client.FetchAsync(Query, CancellationToken.None);

        Assert.Equal(LyricsStatus.Unavailable, result.Status);
    }

    [Fact]
    public async Task Invalid_json_is_unavailable()
    {
        var (client, _) = Create(_ => FakeHandler.Json("not json"));

        var result = await client.FetchAsync(Query, CancellationToken.None);

        Assert.Equal(LyricsStatus.Unavailable, result.Status);
    }

    [Fact]
    public async Task Zero_duration_skips_exact_lookup_and_duration_filter()
    {
        var query = new TrackQuery("Yellow", "Coldplay", TimeSpan.Zero);
        var (client, handler) = Create(_ => FakeHandler.Json($"[{Track(180, "[00:01.00] Any")}]"));

        var result = await client.FetchAsync(query, CancellationToken.None);

        Assert.Equal(LyricsStatus.Synced, result.Status);
        Assert.StartsWith("/api/search", Assert.Single(handler.Requests));
    }

    [Fact]
    public async Task Escapes_reserved_characters()
    {
        var query = new TrackQuery("Rock & Roll", "AC/DC", TimeSpan.FromSeconds(267));
        var (client, handler) = Create(_ => FakeHandler.Json(Track(267, "[00:01.00] Line")));

        await client.FetchAsync(query, CancellationToken.None);

        Assert.Equal("/api/get?track_name=Rock%20%26%20Roll&artist_name=AC%2FDC&duration=267", handler.Requests[0]);
    }

    [Fact]
    public async Task Cancellation_propagates()
    {
        var (client, _) = Create(_ => FakeHandler.Json(Track(267, "[00:01.00] Line")));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.FetchAsync(Query, cancelled.Token));
    }

    private static string Record(string? trackName, string? artistName, double duration, string synced = "[00:01.00] Line") =>
        JsonSerializer.Serialize(new { trackName, artistName, duration, instrumental = false, syncedLyrics = synced });

    private static Task<LyricsResult> Search(TrackQuery query, params string[] records)
    {
        var (client, _) = Create(url => url.StartsWith("/api/get")
            ? NotFound
            : FakeHandler.Json($"[{string.Join(',', records)}]"));
        return client.FetchAsync(query, CancellationToken.None);
    }

    [Theory]
    // Case, diacritics, punctuation and width.
    [InlineData("Halo", "Beyoncé", "HALO", "beyonce")]
    [InlineData("Don't Stop Me Now", "Queen", "Don\u2019t Stop Me Now!", "Queen")]
    [InlineData("T.N.T.", "AC/DC", "TNT", "ACDC")]
    [InlineData("Song", "Tokyo", "\uFF33\uFF4F\uFF4E\uFF47", "Tokyo")]
    // Suffixes on either side.
    [InlineData("Yellow - Remastered 2011", "Coldplay", "Yellow", "Coldplay")]
    [InlineData("Yellow", "Coldplay", "Yellow (Live in Buenos Aires)", "Coldplay")]
    [InlineData("Stay", "The Kid LAROI, Justin Bieber", "Stay (with Justin Bieber)", "Justin Bieber & The Kid LAROI")]
    [InlineData("Yoru ni Kakeru", "YOASOBI", "夜に駆ける (Yoru ni Kakeru)", "YOASOBI")]
    [InlineData("晴天", "周杰倫", "晴天版", "周杰倫")]
    // Artist spellings.
    [InlineData("Creep", "The Radiohead", "Creep", "Radiohead")]
    [InlineData("Song", "Artist", "Song", "Artist feat. Other")]
    [InlineData("Song", "Simon & Garfunkel", "Song", "Simon and Garfunkel")]
    [InlineData("晴天", "周杰倫", "晴天", "Jay Chou")]
    [InlineData("Group of Blood", "Kino", "Group of Blood", "Кино")]
    // Missing fields are not evidence against a record.
    [InlineData("Song", "Artist", null, null)]
    [InlineData("Song", "", "Song", "Anyone")]
    // Titles made of symbols only.
    [InlineData("÷", "Ed Sheeran", "÷", "Ed Sheeran")]
    public async Task Search_accepts_legitimate_variations(string title, string artist, string? foundTitle, string? foundArtist)
    {
        var query = new TrackQuery(title, artist, TimeSpan.FromSeconds(200));

        var result = await Search(query, Record(foundTitle, foundArtist, 202.5));

        Assert.Equal(LyricsStatus.Synced, result.Status);
    }

    [Theory]
    [InlineData("Yellow", "Coldplay", "Clocks", "Coldplay")]
    [InlineData("Her", "Band", "Heroes", "Band")]
    [InlineData("Yellow", "Coldplay", "Yellow", "Someone Else")]
    [InlineData("÷", "Ed Sheeran", "=", "Ed Sheeran")]
    [InlineData("Yellow", "Coldplay", "Yellow", "311")]
    public async Task Search_rejects_other_songs(string title, string artist, string foundTitle, string foundArtist)
    {
        var query = new TrackQuery(title, artist, TimeSpan.FromSeconds(200));

        var result = await Search(query, Record(foundTitle, foundArtist, 202.5));

        Assert.Equal(LyricsStatus.NotFound, result.Status);
    }

    [Theory]
    [InlineData(200.9, LyricsStatus.Synced)]
    [InlineData(201.5, LyricsStatus.NotFound)]
    public async Task Artist_mismatch_is_forgiven_when_the_duration_is_very_close(double duration, LyricsStatus expected)
    {
        var result = await Search(Query with { Duration = TimeSpan.FromSeconds(200) }, Record("Yellow", "Other", duration));

        Assert.Equal(expected, result.Status);
    }

    [Fact]
    public async Task A_close_duration_does_not_forgive_another_title()
    {
        var result = await Search(Query, Record("Clocks", "Coldplay", 267));

        Assert.Equal(LyricsStatus.NotFound, result.Status);
    }

    [Fact]
    public async Task Without_a_duration_an_artist_mismatch_rejects()
    {
        var result = await Search(Query with { Duration = TimeSpan.Zero }, Record("Yellow", "Other", 267));

        Assert.Equal(LyricsStatus.NotFound, result.Status);
    }

    [Theory]
    [InlineData("Yellow", "Other")]
    [InlineData("Yellow Submarine", "Coldplay")]
    [InlineData("Yellow (Karaoke)", "Coldplay")]
    public async Task Search_prefers_the_better_match_over_the_closer_duration(string worseTitle, string worseArtist)
    {
        var result = await Search(Query,
            Record(worseTitle, worseArtist, 267, "[00:01.00] Worse"),
            Record("Yellow", "Coldplay", 269, "[00:01.00] Better"));

        Assert.Equal("[00:01.00] Better", result.SyncedLyrics);
    }

    [Fact]
    public async Task Synced_text_without_any_timed_line_is_not_usable()
    {
        var (client, handler) = Create(url => url.StartsWith("/api/get")
            ? FakeHandler.Json(Track(267, "just words"))
            : FakeHandler.Json($"[{Track(267, "[ar:Coldplay]")},{Track(268, "[00:01.00] Real")}]"));

        var result = await client.FetchAsync(Query, CancellationToken.None);

        Assert.Equal("[00:01.00] Real", result.SyncedLyrics);
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task Null_fields_in_a_record_do_not_fail_the_lookup()
    {
        var result = await Search(Query,
            """{"trackName":null,"artistName":null,"duration":null,"instrumental":false,"syncedLyrics":null}""",
            Record("Yellow", "Coldplay", 267));

        Assert.Equal(LyricsStatus.Synced, result.Status);
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task Throttling_reports_the_retry_after_header(HttpStatusCode status)
    {
        var (client, handler) = Create(_ =>
        {
            var response = new HttpResponseMessage(status);
            response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(42));
            return response;
        });

        var result = await client.FetchAsync(Query, CancellationToken.None);

        Assert.Equal(LyricsStatus.Unavailable, result.Status);
        Assert.Equal(TimeSpan.FromSeconds(42), result.RetryAfter);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task Retry_after_date_is_measured_from_the_server_clock()
    {
        var now = new DateTimeOffset(2001, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var (client, _) = Create(url =>
        {
            if (url.StartsWith("/api/get")) return NotFound;
            var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            response.Headers.Date = now;
            response.Headers.RetryAfter = new RetryConditionHeaderValue(now.AddSeconds(90));
            return response;
        });

        var result = await client.FetchAsync(Query, CancellationToken.None);

        Assert.Equal(TimeSpan.FromSeconds(90), result.RetryAfter);
    }
}
