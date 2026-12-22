using System.IO;
using SpotifyTaskbarWidget.Core;
using Windows.Media.Control;
using Windows.Storage.Streams;
using PlaybackStatus = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;

namespace SpotifyTaskbarWidget;

public sealed record TrackSnapshot(string Title, string Artist, TimeSpan Duration, byte[]? Thumbnail);

// What the player is doing and which commands it accepts right now; default means "nothing to control".
public readonly record struct PlaybackState(bool IsPlaying, bool CanToggle, bool CanPrevious, bool CanNext);

public sealed class MediaWatcher
{
    // Real covers are a few hundred kilobytes; anything this large is not worth holding for a 64 pixel image.
    private const int ArtworkLimit = 8 * 1024 * 1024;

    // A player that hangs must not hold up the song of the one that replaces it.
    private static readonly TimeSpan AnswerLimit = TimeSpan.FromSeconds(10);

    private readonly PositionClock clock;

    // Held while the player is read and the result applied and announced, so an older answer never lands after
    // a newer one. It is taken on pool threads only and never across an await: Windows' event callbacks just
    // queue work, and the UI thread never waits for a slow player.
    private readonly object gate = new();
    private readonly CoalescedWork sessions;
    private readonly CoalescedWork playback;
    private readonly CoalescedWork timeline;
    private readonly CoalescedWork media;

    private GlobalSystemMediaTransportControlsSessionManager? manager;
    private Attachment? attached;
    private Published? published;
    private bool saidNoTrack;
    private int mediaVersion;

    // Raised on pool threads while the gate is held, in the order things happened, as is the clock's Changed.
    // Handlers must only post to their own thread; one that waits for the UI there could deadlock.
    public event Action<TrackSnapshot?>? TrackChanged;

    // Also raised when only the available commands change. A burst of player events can give a single call.
    public event Action<PlaybackState>? PlaybackChanged;

    public MediaWatcher(PositionClock clock)
    {
        this.clock = clock;
        sessions = new CoalescedWork(_ => Locked(Attach));
        playback = new CoalescedWork(_ => Locked(ReadPlayback));
        timeline = new CoalescedWork(_ => Locked(ReadTimeline));
        media = new CoalescedWork(PublishAsync);
    }

    // One Spotify session. Work that was started for an older attachment is dropped.
    private sealed class Attachment(Session session)
    {
        public Session Session => session;

        // null marks "first track after attaching": its timeline report is current, so the clock must not be reset.
        public string? TrackKey;
        public TimeSpan TrackDuration;
    }

    // What the last TrackChanged was made from; the same again is not worth reading the artwork for.
    private readonly record struct Published(string Key, TimeSpan Duration, int MediaVersion);

    public async Task StartAsync()
    {
        manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        manager.SessionsChanged += (_, _) => sessions.Request(DateTimeOffset.UtcNow);
        sessions.Request(DateTimeOffset.UtcNow);
    }

    public Task<bool> PreviousAsync() => CommandAsync(async session => await session.TrySkipPreviousAsync());

    public Task<bool> NextAsync() => CommandAsync(async session => await session.TrySkipNextAsync());

    // True as well when the player is already in the wanted state.
    public Task<bool> SetPlayingAsync(bool play) => CommandAsync(async session =>
    {
        var info = session.GetPlaybackInfo();
        var controls = info.Controls;
        bool? playing = info.PlaybackStatus switch
        {
            PlaybackStatus.Playing => true,
            PlaybackStatus.Paused or PlaybackStatus.Stopped => false,
            _ => null,
        };
        var canDirect = play ? controls.IsPlayEnabled : controls.IsPauseEnabled;
        return PlayRequest.Choose(play, playing, canDirect, controls.IsPlayPauseToggleEnabled) switch
        {
            PlayAction.None => true,
            PlayAction.Toggle => await session.TryTogglePlayPauseAsync(),
            _ => play ? await session.TryPlayAsync() : await session.TryPauseAsync(),
        };
    });

    // On the pool, because the caller is the UI thread and must not wait for the gate or the player.
    private Task<bool> CommandAsync(Func<Session, Task<bool>> command) => Task.Run(async () =>
    {
        try
        {
            Session? session;
            lock (gate) session = attached?.Session;
            return session is not null && await command(session);
        }
        catch (Exception)
        {
            // Spotify can exit while the command is on its way.
            return false;
        }
    });

    private Task Locked(Action work)
    {
        lock (gate) work();
        return Task.CompletedTask;
    }

    private void Attach()
    {
        var found = FindSpotify();
        if (found is null)
        {
            // Other apps' sessions come and go too; without Spotify that changes nothing.
            if (attached is not null || !saidNoTrack) Detach();
            return;
        }
        if (found == attached?.Session) return;

        // Windows does not promise the same object for the same session, so getting here must stay cheap:
        // the clock skips a report it has seen and PublishAsync skips a song that is already shown.
        try
        {
            // Before leaving the old session, so no event falls in between.
            Subscribe(found);
        }
        catch (Exception)
        {
            // Spotify can be exiting while still listed; SessionsChanged follows with the new list.
            Unsubscribe(found);
            Detach();
            return;
        }
        if (attached is not null) Unsubscribe(attached.Session);
        attached = new Attachment(found);
        clock.SwitchSession();

        ReadPlayback();
        ReadTimeline();
        media.Request(DateTimeOffset.UtcNow);
    }

    private void Detach()
    {
        if (attached is not null) Unsubscribe(attached.Session);
        attached = null;
        clock.Clear();
        PlaybackChanged?.Invoke(default);
        AnnounceNoTrack();
    }

    private void AnnounceNoTrack()
    {
        if (saidNoTrack) return;
        saidNoTrack = true;
        published = null;
        TrackChanged?.Invoke(null);
    }

    private Session? FindSpotify()
    {
        try
        {
            return manager!.GetSessions().FirstOrDefault(IsSpotify);
        }
        catch (Exception)
        {
            // The list can change while it is being read; SessionsChanged follows with the new one.
            return null;
        }
    }

    private static bool IsSpotify(Session candidate)
    {
        try
        {
            return candidate.SourceAppUserModelId.Contains("Spotify", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception)
        {
            // Another app's session that just ended must not hide Spotify's.
            return false;
        }
    }

    private void Subscribe(Session session)
    {
        session.MediaPropertiesChanged += OnMediaChanged;
        session.PlaybackInfoChanged += OnPlaybackChanged;
        session.TimelinePropertiesChanged += OnTimelineChanged;
    }

    private void Unsubscribe(Session session)
    {
        try
        {
            session.MediaPropertiesChanged -= OnMediaChanged;
            session.PlaybackInfoChanged -= OnPlaybackChanged;
            session.TimelinePropertiesChanged -= OnTimelineChanged;
        }
        catch (Exception)
        {
            // The session is already gone, and its events with it.
        }
    }

    // The queued work reads whatever is attached by then, so a late event of an old session does no harm.
    private void OnMediaChanged(Session sender, MediaPropertiesChangedEventArgs args)
    {
        Interlocked.Increment(ref mediaVersion);
        media.Request(DateTimeOffset.UtcNow);
    }

    private void OnPlaybackChanged(Session sender, PlaybackInfoChangedEventArgs args) => playback.Request(DateTimeOffset.UtcNow);

    private void OnTimelineChanged(Session sender, TimelinePropertiesChangedEventArgs args) => timeline.Request(DateTimeOffset.UtcNow);

    private void ReadPlayback()
    {
        if (attached is null) return;
        try
        {
            var info = attached.Session.GetPlaybackInfo();
            var controls = info.Controls;
            var playing = info.PlaybackStatus == PlaybackStatus.Playing;
            var state = new PlaybackState(
                playing,
                controls.IsPlayPauseToggleEnabled || (playing ? controls.IsPauseEnabled : controls.IsPlayEnabled),
                controls.IsPreviousEnabled,
                controls.IsNextEnabled);
            clock.SetPlayback(playing, info.PlaybackRate ?? 1.0, DateTimeOffset.UtcNow);
            PlaybackChanged?.Invoke(state);
        }
        catch (Exception)
        {
            // Spotify can exit between raising the event and answering; SessionsChanged then reports the idle state.
        }
    }

    private void ReadTimeline()
    {
        if (attached is null) return;
        try
        {
            var report = ReportOf(attached.Session);
            clock.SyncTimeline(report, DateTimeOffset.UtcNow);
            if (report.Duration != attached.TrackDuration) media.Request(DateTimeOffset.UtcNow);
        }
        catch (Exception)
        {
            // As above: the session went away mid-call.
        }
    }

    private static TimelineReport ReportOf(Session session)
    {
        var properties = session.GetTimelineProperties();
        return new TimelineReport(properties.Position, properties.EndTime - properties.StartTime, properties.LastUpdatedTime);
    }

    private async Task PublishAsync(DateTimeOffset changedAt)
    {
        Attachment? source;
        lock (gate) source = attached;
        if (source is null) return;

        try
        {
            // Read before asking: an event during the call may be about something the answer does not have yet.
            var version = Volatile.Read(ref mediaVersion);
            var properties = await source.Session.TryGetMediaPropertiesAsync().AsTask().WaitAsync(AnswerLimit);

            Published song;
            lock (gate)
            {
                if (attached != source) return;
                if (string.IsNullOrWhiteSpace(properties?.Title))
                {
                    // Titles go blank for a moment between songs, so this does not end the track that was on.
                    AnnounceNoTrack();
                    return;
                }

                var key = $"{properties.Artist}|{properties.Title}";
                var report = ReportOf(source.Session);
                if (source.TrackKey is not null && key != source.TrackKey)
                    clock.StartTrack(report, changedAt, DateTimeOffset.UtcNow);
                else
                    clock.SyncTimeline(report, DateTimeOffset.UtcNow);
                source.TrackKey = key;
                source.TrackDuration = report.Duration;

                song = new Published(key, report.Duration, version);
                if (song == published) return;
            }

            var thumbnail = await ReadArtworkAsync(properties.Thumbnail);
            lock (gate)
            {
                if (attached != source) return;
                published = song;
                saidNoTrack = false;
                TrackChanged?.Invoke(new TrackSnapshot(properties.Title, properties.Artist, song.Duration, thumbnail));
            }
        }
        catch (Exception)
        {
            // Spotify can exit while a call is in flight; SessionsChanged then reports the idle state.
        }
    }

    private static async Task<byte[]?> ReadArtworkAsync(IRandomAccessStreamReference? reference)
    {
        if (reference is null) return null;

        try
        {
            using var timeout = new CancellationTokenSource(AnswerLimit);
            using var source = await reference.OpenReadAsync().AsTask(timeout.Token).WaitAsync(timeout.Token);
            if (source.Size > ArtworkLimit) return null;

            using var stream = source.AsStreamForRead();
            return await LimitedReader.ReadAsync(stream, (int)source.Size, ArtworkLimit, timeout.Token);
        }
        catch (Exception)
        {
            // Unreadable artwork must not also drop the title and artist.
            return null;
        }
    }
}
