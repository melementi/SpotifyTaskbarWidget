using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace SpotifyTaskbarWidget.Core;

public sealed class LrclibClient(HttpClient http)
{
    private const double DurationToleranceSeconds = 3;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record Track(string? TrackName, string? ArtistName, double? Duration, bool Instrumental, string? SyncedLyrics);

    private sealed class ThrottledException(TimeSpan? retryAfter) : HttpRequestException
    {
        public TimeSpan? RetryAfter => retryAfter;
    }

    public async Task<LyricsResult> FetchAsync(TrackQuery query, CancellationToken ct)
    {
        try
        {
            var match = query.Duration > TimeSpan.Zero ? await GetExactAsync(query, ct) : null;
            match ??= await SearchAsync(query.Title, query.Artist, query, ct);

            if (match is null)
            {
                var title = TitleCleaner.Clean(query.Title);
                var artist = TitleCleaner.PrimaryArtist(query.Artist);
                if (title != query.Title || artist != query.Artist)
                    match = await SearchAsync(title, artist, query, ct);
            }

            return match switch
            {
                null => new LyricsResult(LyricsStatus.NotFound),
                { Instrumental: true } => new LyricsResult(LyricsStatus.Instrumental),
                _ => new LyricsResult(LyricsStatus.Synced, match.SyncedLyrics),
            };
        }
        catch (ThrottledException throttled)
        {
            return new LyricsResult(LyricsStatus.Unavailable) { RetryAfter = throttled.RetryAfter };
        }
        catch (HttpRequestException)
        {
            return new LyricsResult(LyricsStatus.Unavailable);
        }
        catch (JsonException)
        {
            return new LyricsResult(LyricsStatus.Unavailable);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            // HttpClient reports its own timeout as a cancellation.
            return new LyricsResult(LyricsStatus.Unavailable);
        }
    }

    private async Task<Track?> GetExactAsync(TrackQuery query, CancellationToken ct)
    {
        var seconds = ((int)Math.Round(query.Duration.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
        var url = $"api/get?track_name={Escape(query.Title)}&artist_name={Escape(query.Artist)}&duration={seconds}";

        using var response = await http.GetAsync(url, ct);
        // LRCLIB answers 400 instead of 404 for inputs it will not match exactly, such as an empty artist
        // or an episode longer than an hour; the search can still find those.
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest) return null;
        EnsureSuccess(response);

        var track = await response.Content.ReadFromJsonAsync<Track>(Json, ct);
        return Usable(track) ? track : null;
    }

    // Searches by the given title and artist, which may be cleaned; results are judged against the query itself.
    private async Task<Track?> SearchAsync(string title, string artist, TrackQuery query, CancellationToken ct)
    {
        var url = $"api/search?track_name={Escape(title)}&artist_name={Escape(artist)}";

        using var response = await http.GetAsync(url, ct);
        EnsureSuccess(response);

        var tracks = await response.Content.ReadFromJsonAsync<List<Track?>>(Json, ct) ?? [];
        var seconds = query.Duration.TotalSeconds;
        double Off(Track track) => seconds > 0 ? Math.Abs((track.Duration ?? 0) - seconds) : 0;

        // Best match first, then a timed text over "instrumental", then the closest length.
        var ranked = tracks.OfType<Track>()
            .Where(track => Off(track) <= DurationToleranceSeconds)
            .Select(track => (Track: track, Rank: TrackMatch.Rank(query, track.TrackName, track.ArtistName, track.Duration ?? 0)))
            .Where(candidate => candidate.Rank is not null)
            .OrderBy(candidate => candidate.Rank)
            .ThenBy(candidate => candidate.Track.Instrumental)
            .ThenBy(candidate => Off(candidate.Track));

        // Checked last and lazily, so only the texts ahead of the winner are scanned.
        return ranked.Select(candidate => candidate.Track).FirstOrDefault(Usable);
    }

    private static void EnsureSuccess(HttpResponseMessage response)
    {
        if (response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable)
            throw new ThrottledException(RetryAfterOf(response));
        response.EnsureSuccessStatusCode();
    }

    private static TimeSpan? RetryAfterOf(HttpResponseMessage response)
    {
        var header = response.Headers.RetryAfter;
        // A date is measured from the server's own clock, since ours may be off.
        var wait = header?.Delta ?? header?.Date - (response.Headers.Date ?? DateTimeOffset.UtcNow);
        return wait > TimeSpan.Zero ? wait : null;
    }

    private static bool Usable(Track? track) =>
        track is not null && (track.Instrumental || LrcParser.HasLines(track.SyncedLyrics));

    private static string Escape(string value) => Uri.EscapeDataString(value);
}
