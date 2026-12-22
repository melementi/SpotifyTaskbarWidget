namespace SpotifyTaskbarWidget.Core;

// The position as the player last reported it, and when that was.
public readonly record struct TimelineReport(TimeSpan Position, TimeSpan Duration, DateTimeOffset ReportedAt);

public sealed class PositionClock(TimeSpan offset)
{
    // A new track's timeline can arrive this long before the event that announces the track.
    private static readonly TimeSpan ReportLead = TimeSpan.FromSeconds(2);

    private readonly object gate = new();
    private TimeSpan position;
    private TimeSpan duration;
    private DateTimeOffset reportedAt;
    private TimelineReport? seen;
    private bool newSession;
    private DateTimeOffset appliedAt;
    // When the current duration first showed up; null once a track has claimed it.
    private DateTimeOffset? durationSince;
    private bool playing;
    private double rate = 1.0;

    public event Action? Changed;

    public void SetPlayback(bool playing, double rate, DateTimeOffset now)
    {
        lock (gate)
        {
            if (playing == this.playing && rate == this.rate) return;
            position = RawAt(now);
            reportedAt = now;
            this.playing = playing;
            this.rate = rate;
        }
        Changed?.Invoke();
    }

    public void SyncTimeline(TimelineReport report, DateTimeOffset now)
    {
        bool changed;
        lock (gate) changed = Apply(report, now);
        if (changed) Changed?.Invoke();
    }

    // Starts the new track from zero, unless the player has already reported where it really starts:
    // a podcast resumes in the middle.
    public void StartTrack(TimelineReport report, DateTimeOffset changedAt, DateTimeOffset now)
    {
        bool changed;
        lock (gate)
        {
            changed = Apply(report, now);
            // A duration that appeared together with the track is the new track's, and so is its position.
            var reported = appliedAt > changedAt || durationSince >= changedAt - ReportLead;
            durationSince = null;
            if (!reported)
            {
                position = TimeSpan.Zero;
                reportedAt = changedAt;
                changed = true;
            }
        }
        if (changed) Changed?.Invoke();
    }

    // Another session's reports cannot be compared with the previous ones, so its first may be older.
    public void SwitchSession()
    {
        lock (gate) newSession = true;
    }

    public void Clear()
    {
        lock (gate)
        {
            position = TimeSpan.Zero;
            duration = TimeSpan.Zero;
            seen = null;
            appliedAt = default;
            durationSince = null;
            playing = false;
        }
        Changed?.Invoke();
    }

    public TimeSpan Now(DateTimeOffset now)
    {
        lock (gate) return Shifted(now);
    }

    // How far the song itself has played, from 0 to 1; the lyric offset does not move it. null: length unknown.
    public double? Progress(DateTimeOffset now)
    {
        lock (gate)
        {
            if (duration <= TimeSpan.Zero) return null;
            return Math.Clamp(RawAt(now) / duration, 0, 1);
        }
    }

    // null: the position will not get there, because nothing plays or the song ends first.
    public TimeSpan? Until(TimeSpan target, DateTimeOffset now)
    {
        lock (gate)
        {
            if (!playing || rate <= 0) return null;
            if (Shifted(now) >= target) return TimeSpan.Zero;
            if (duration > TimeSpan.Zero && target > duration + offset) return null;
            // Not measured from Shifted: a negative offset holds that at zero while the song already moves.
            return (target - offset - RawAt(now)) / rate;
        }
    }

    private bool Apply(TimelineReport report, DateTimeOffset now)
    {
        // Players that never set a time leave it at the 1601 epoch.
        var timed = report.ReportedAt.Year >= 2000;
        // A last report from the future means a wrong time or a clock set back; it must not block the real ones.
        if (timed && !newSession && report.ReportedAt < seen?.ReportedAt && seen?.ReportedAt <= now) return false;

        var sameTime = report.ReportedAt == seen?.ReportedAt;
        var known = sameTime && report.Position == seen?.Position;
        // A time that is missing, in the future or stuck says nothing; the position is then as old as this read.
        var at = timed && !sameTime && report.ReportedAt <= now ? report.ReportedAt : now;
        seen = report;
        newSession = false;

        var changed = false;
        if (report.Duration != duration)
        {
            duration = report.Duration;
            if (duration > TimeSpan.Zero) durationSince = at;
            changed = true;
        }
        if (!known)
        {
            position = report.Position;
            reportedAt = at;
            appliedAt = at;
            changed = true;
        }
        return changed;
    }

    private TimeSpan Shifted(DateTimeOffset now)
    {
        var shifted = RawAt(now) + offset;
        return shifted < TimeSpan.Zero ? TimeSpan.Zero : shifted;
    }

    private TimeSpan RawAt(DateTimeOffset now)
    {
        var elapsed = playing && now > reportedAt ? (now - reportedAt) * rate : TimeSpan.Zero;
        var raw = position + elapsed;
        return duration > TimeSpan.Zero && raw > duration ? duration : raw;
    }
}
