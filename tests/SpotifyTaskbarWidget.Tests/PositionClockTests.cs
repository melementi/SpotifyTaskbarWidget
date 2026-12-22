using SpotifyTaskbarWidget.Core;

namespace SpotifyTaskbarWidget.Tests;

public class PositionClockTests
{
    private static readonly DateTimeOffset T0 = new(2026, 9, 30, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Length = TimeSpan.FromSeconds(200);

    private static TimeSpan Seconds(double value) => TimeSpan.FromSeconds(value);

    // Reads the report at the moment it was made, unless the test says it was read later.
    private static void Report(
        PositionClock clock, TimeSpan position, DateTimeOffset reportedAt, TimeSpan duration, DateTimeOffset? now = null) =>
        clock.SyncTimeline(new TimelineReport(position, duration, reportedAt), now ?? reportedAt);

    private static PositionClock Playing(TimeSpan offset = default)
    {
        var clock = new PositionClock(offset);
        clock.SetPlayback(true, 1.0, T0);
        return clock;
    }

    [Fact]
    public void Paused_clock_returns_the_reported_position()
    {
        var clock = new PositionClock(TimeSpan.Zero);
        Report(clock, Seconds(60), T0, Length);

        Assert.Equal(Seconds(60), clock.Now(T0 + Seconds(30)));
    }

    [Fact]
    public void Playing_clock_interpolates_from_the_report_time()
    {
        var clock = new PositionClock(TimeSpan.Zero);
        clock.SetPlayback(true, 1.0, T0);
        Report(clock, Seconds(60), T0, Length);

        Assert.Equal(Seconds(65), clock.Now(T0 + Seconds(5)));
    }

    [Fact]
    public void Old_report_at_startup_is_extrapolated_to_now()
    {
        var clock = new PositionClock(TimeSpan.Zero);
        clock.SetPlayback(true, 1.0, T0);
        Report(clock, Seconds(60), T0 - Seconds(30), Length);

        Assert.Equal(Seconds(90), clock.Now(T0));
    }

    [Fact]
    public void Position_is_clamped_to_the_track_duration()
    {
        var clock = new PositionClock(TimeSpan.Zero);
        clock.SetPlayback(true, 1.0, T0);
        Report(clock, Seconds(60), T0, Length);

        Assert.Equal(Length, clock.Now(T0 + TimeSpan.FromHours(1)));
    }

    [Fact]
    public void Unknown_duration_does_not_clamp()
    {
        var clock = new PositionClock(TimeSpan.Zero);
        clock.SetPlayback(true, 1.0, T0);
        Report(clock, Seconds(60), T0, TimeSpan.Zero);

        Assert.Equal(Seconds(360), clock.Now(T0 + Seconds(300)));
    }

    [Fact]
    public void Offset_is_added()
    {
        var clock = new PositionClock(TimeSpan.FromMilliseconds(500));
        clock.SetPlayback(true, 1.0, T0);
        Report(clock, Seconds(60), T0, Length);

        Assert.Equal(Seconds(65.5), clock.Now(T0 + Seconds(5)));
    }

    [Fact]
    public void Negative_offset_never_gives_a_negative_position()
    {
        var clock = new PositionClock(TimeSpan.FromSeconds(-5));
        Report(clock, Seconds(1), T0, Length);

        Assert.Equal(TimeSpan.Zero, clock.Now(T0));
    }

    [Fact]
    public void Pause_freezes_the_position()
    {
        var clock = new PositionClock(TimeSpan.Zero);
        clock.SetPlayback(true, 1.0, T0);
        Report(clock, Seconds(60), T0, Length);
        clock.SetPlayback(false, 1.0, T0 + Seconds(5));

        Assert.Equal(Seconds(65), clock.Now(T0 + Seconds(50)));
    }

    [Fact]
    public void Resume_ignores_a_timeline_report_already_applied()
    {
        var clock = new PositionClock(TimeSpan.Zero);
        clock.SetPlayback(true, 1.0, T0);
        Report(clock, Seconds(60), T0, Length);
        clock.SetPlayback(false, 1.0, T0 + Seconds(5));

        clock.SetPlayback(true, 1.0, T0 + Seconds(100));
        Report(clock, Seconds(60), T0, Length);

        Assert.Equal(Seconds(67), clock.Now(T0 + Seconds(102)));
    }

    [Fact]
    public void A_new_track_starts_from_zero_and_ignores_the_previous_tracks_report()
    {
        var clock = new PositionClock(TimeSpan.Zero);
        clock.SetPlayback(true, 1.0, T0);
        Report(clock, Seconds(60), T0, Length);

        clock.StartTrack(new TimelineReport(Seconds(60), Length, T0), T0 + Seconds(10), T0 + Seconds(10));
        Report(clock, Seconds(60), T0, Length);

        Assert.Equal(Seconds(2), clock.Now(T0 + Seconds(12)));
    }

    [Fact]
    public void New_report_after_a_track_change_is_applied()
    {
        var clock = new PositionClock(TimeSpan.Zero);
        clock.SetPlayback(true, 1.0, T0);
        Report(clock, Seconds(60), T0, Length);
        clock.StartTrack(new TimelineReport(Seconds(60), Length, T0), T0 + Seconds(10), T0 + Seconds(10));

        Report(clock, Seconds(30), T0 + Seconds(11), Length);

        Assert.Equal(Seconds(31), clock.Now(T0 + Seconds(12)));
    }

    [Fact]
    public void Report_for_the_new_track_applied_before_the_track_change_is_kept()
    {
        var clock = new PositionClock(TimeSpan.Zero);
        clock.SetPlayback(true, 1.0, T0);
        Report(clock, Seconds(60), T0, Length);
        var changedAt = T0 + Seconds(10);

        var report = new TimelineReport(Seconds(0), Length, changedAt + TimeSpan.FromMilliseconds(50));
        clock.SyncTimeline(report, report.ReportedAt);
        clock.StartTrack(report, changedAt, report.ReportedAt);

        Assert.Equal(Seconds(1.95), clock.Now(T0 + Seconds(12)));
    }

    [Fact]
    public void Playback_rate_scales_elapsed_time()
    {
        var clock = new PositionClock(TimeSpan.Zero);
        clock.SetPlayback(true, 2.0, T0);
        Report(clock, Seconds(10), T0, Length);

        Assert.Equal(Seconds(20), clock.Now(T0 + Seconds(5)));
    }

    [Fact]
    public void Until_is_the_wall_clock_wait_to_reach_a_position()
    {
        var clock = new PositionClock(TimeSpan.Zero);
        clock.SetPlayback(true, 1.0, T0);
        Report(clock, Seconds(60), T0, Length);

        Assert.Equal(Seconds(5), clock.Until(Seconds(70), T0 + Seconds(5)));
    }

    [Fact]
    public void Until_accounts_for_rate_and_offset()
    {
        var clock = new PositionClock(TimeSpan.FromSeconds(1));
        clock.SetPlayback(true, 2.0, T0);
        Report(clock, Seconds(10), T0, Length);

        Assert.Equal(Seconds(4.5), clock.Until(Seconds(20), T0));
    }

    [Fact]
    public void Until_a_passed_position_is_zero()
    {
        var clock = new PositionClock(TimeSpan.Zero);
        clock.SetPlayback(true, 1.0, T0);
        Report(clock, Seconds(60), T0, Length);

        Assert.Equal(TimeSpan.Zero, clock.Until(Seconds(30), T0));
    }

    [Fact]
    public void Until_is_null_while_paused()
    {
        var clock = new PositionClock(TimeSpan.Zero);
        Report(clock, Seconds(60), T0, Length);

        Assert.Null(clock.Until(Seconds(70), T0));
    }

    [Fact]
    public void Changed_is_raised_only_when_the_position_model_changes()
    {
        var clock = new PositionClock(TimeSpan.Zero);
        var raised = 0;
        clock.Changed += () => raised++;

        clock.SetPlayback(true, 1.0, T0);
        clock.SetPlayback(true, 1.0, T0 + Seconds(1));
        Report(clock, Seconds(60), T0, Length);
        Report(clock, Seconds(60), T0, Length);
        clock.StartTrack(new TimelineReport(Seconds(60), Length, T0), T0 - Seconds(1), T0);
        clock.StartTrack(new TimelineReport(Seconds(60), Length, T0), T0 + Seconds(10), T0 + Seconds(10));

        Assert.Equal(3, raised);
    }

    [Fact]
    public void A_report_older_than_the_applied_one_is_ignored()
    {
        var clock = Playing();
        Report(clock, Seconds(60), T0, Length);
        Report(clock, Seconds(10), T0 - Seconds(5), Seconds(100), T0);

        Assert.Equal(Seconds(61), clock.Now(T0 + Seconds(1)));
        Assert.Equal(61.0 / 200, clock.Progress(T0 + Seconds(1)));
    }

    [Fact]
    public void A_new_session_may_report_an_older_time()
    {
        var clock = Playing();
        Report(clock, Seconds(60), T0, Length);

        clock.SwitchSession();
        Report(clock, Seconds(10), T0 - Seconds(5), Length, T0);

        Assert.Equal(Seconds(15), clock.Now(T0));
    }

    [Fact]
    public void Attaching_to_the_same_session_again_does_not_apply_its_report_twice()
    {
        var clock = Playing();
        Report(clock, Seconds(60), T0, Length);
        clock.SetPlayback(false, 1.0, T0 + Seconds(5));

        clock.SwitchSession();
        clock.SetPlayback(true, 1.0, T0 + Seconds(100));
        Report(clock, Seconds(60), T0, Length, T0 + Seconds(100));

        Assert.Equal(Seconds(65), clock.Now(T0 + Seconds(100)));
    }

    [Fact]
    public void A_report_from_the_future_counts_from_now_and_does_not_block_later_ones()
    {
        var clock = Playing();
        Report(clock, Seconds(60), T0 + TimeSpan.FromHours(2), Length, T0);
        Assert.Equal(Seconds(61), clock.Now(T0 + Seconds(1)));

        Report(clock, Seconds(30), T0 + Seconds(2), Length);
        Assert.Equal(Seconds(31), clock.Now(T0 + Seconds(3)));
    }

    [Fact]
    public void Reports_are_accepted_after_the_system_clock_was_set_back()
    {
        var clock = Playing();
        Report(clock, Seconds(60), T0, Length);

        var earlier = T0 - TimeSpan.FromHours(1);
        Report(clock, Seconds(70), earlier, Length);

        Assert.Equal(Seconds(71), clock.Now(earlier + Seconds(1)));
    }

    [Fact]
    public void Reports_without_a_time_count_from_when_they_were_read()
    {
        var clock = Playing();
        Report(clock, Seconds(60), DateTimeOffset.FromFileTime(0), Length, T0);
        Assert.Equal(Seconds(61), clock.Now(T0 + Seconds(1)));

        // Reading the same report again says nothing new.
        Report(clock, Seconds(60), DateTimeOffset.FromFileTime(0), Length, T0 + Seconds(2));
        Assert.Equal(Seconds(63), clock.Now(T0 + Seconds(3)));

        Report(clock, Seconds(90), DateTimeOffset.FromFileTime(0), Length, T0 + Seconds(4));
        Assert.Equal(Seconds(91), clock.Now(T0 + Seconds(5)));
    }

    [Fact]
    public void A_timed_report_is_applied_even_if_an_untimed_one_was_read_just_after_it_was_made()
    {
        var clock = Playing();
        Report(clock, Seconds(0), DateTimeOffset.FromFileTime(0), TimeSpan.Zero, T0 + Seconds(1));
        Report(clock, Seconds(60), T0, Length, T0 + Seconds(1));

        Assert.Equal(Seconds(61), clock.Now(T0 + Seconds(1)));
    }

    [Fact]
    public void A_frozen_report_time_does_not_hide_new_positions()
    {
        var clock = Playing();
        Report(clock, Seconds(10), T0, Length);
        Report(clock, Seconds(100), T0, Length, T0 + Seconds(20));

        Assert.Equal(Seconds(101), clock.Now(T0 + Seconds(21)));
    }

    [Fact]
    public void A_resumed_podcast_keeps_the_position_reported_just_before_the_track_change()
    {
        var clock = Playing();
        Report(clock, Seconds(60), T0, Length);
        var changedAt = T0 + Seconds(100);

        var resumed = new TimelineReport(TimeSpan.FromMinutes(20), TimeSpan.FromHours(1), changedAt - Seconds(0.1));
        clock.SyncTimeline(resumed, changedAt);
        clock.StartTrack(resumed, changedAt, changedAt + Seconds(0.2));

        Assert.Equal(TimeSpan.FromMinutes(20) + Seconds(0.1), clock.Now(changedAt));
    }

    [Fact]
    public void A_resumed_podcast_keeps_a_position_first_read_at_the_track_change()
    {
        var clock = Playing();
        Report(clock, Seconds(60), T0, Length);
        var changedAt = T0 + Seconds(100);

        clock.StartTrack(
            new TimelineReport(TimeSpan.FromMinutes(20), TimeSpan.FromHours(1), changedAt - Seconds(0.1)), changedAt, changedAt);

        Assert.Equal(TimeSpan.FromMinutes(20) + Seconds(0.1), clock.Now(changedAt));
    }

    [Fact]
    public void A_last_report_of_the_previous_track_is_not_taken_for_the_new_one()
    {
        var clock = Playing();
        Report(clock, Seconds(60), T0, Length);
        var changedAt = T0 + Seconds(100);

        clock.StartTrack(new TimelineReport(Seconds(159), Length, changedAt - Seconds(1)), changedAt, changedAt);

        Assert.Equal(Seconds(1), clock.Now(changedAt + Seconds(1)));
    }

    [Fact]
    public void A_report_is_claimed_by_one_track_only()
    {
        var clock = Playing();
        Report(clock, Seconds(60), T0, Length);
        var first = T0 + Seconds(100);
        var resumed = new TimelineReport(TimeSpan.FromMinutes(20), TimeSpan.FromHours(1), first - Seconds(0.1));
        clock.StartTrack(resumed, first, first);

        clock.StartTrack(resumed, first + Seconds(1), first + Seconds(1));

        Assert.Equal(Seconds(1), clock.Now(first + Seconds(2)));
    }

    [Fact]
    public void A_report_made_just_before_a_track_change_but_read_after_it_is_applied()
    {
        var clock = Playing();
        Report(clock, Seconds(60), T0, Length);
        var changedAt = T0 + Seconds(100);
        clock.StartTrack(new TimelineReport(Seconds(60), Length, T0), changedAt, changedAt);

        Report(clock, Seconds(30), changedAt - Seconds(0.1), Seconds(300), changedAt + Seconds(0.1));

        Assert.Equal(Seconds(31.1), clock.Now(changedAt + Seconds(1)));
    }

    [Fact]
    public void An_untimed_player_starts_a_new_track_from_zero()
    {
        var clock = Playing();
        var report = new TimelineReport(TimeSpan.Zero, TimeSpan.Zero, DateTimeOffset.FromFileTime(0));
        clock.SyncTimeline(report, T0);

        clock.StartTrack(report, T0 + Seconds(100), T0 + Seconds(100));

        Assert.Equal(Seconds(1), clock.Now(T0 + Seconds(101)));
    }

    [Fact]
    public void Clear_forgets_the_song()
    {
        var clock = Playing();
        Report(clock, Seconds(60), T0, Length);

        clock.Clear();

        Assert.Equal(TimeSpan.Zero, clock.Now(T0 + Seconds(10)));
        Assert.Null(clock.Progress(T0 + Seconds(10)));
        Assert.Null(clock.Until(Seconds(5), T0 + Seconds(10)));
    }

    [Fact]
    public void Changed_is_raised_when_only_the_duration_changes()
    {
        var clock = Playing();
        Report(clock, Seconds(60), T0, Length);
        var raised = 0;
        clock.Changed += () => raised++;

        Report(clock, Seconds(60), T0, Seconds(300));

        Assert.Equal(1, raised);
        Assert.Equal(Seconds(190), clock.Until(Seconds(250), T0));
    }

    [Theory]
    [InlineData(0, 200, 140.0)]
    [InlineData(0, 201, null)]
    [InlineData(2, 201, 139.0)]
    [InlineData(2, 203, null)]
    [InlineData(-2, 198, 140.0)]
    [InlineData(-2, 199, null)]
    public void Until_is_null_when_the_track_ends_before_the_target(double offset, double target, double? expected)
    {
        var clock = Playing(Seconds(offset));
        Report(clock, Seconds(60), T0, Length);

        Assert.Equal(expected, clock.Until(Seconds(target), T0)?.TotalSeconds);
    }

    [Fact]
    public void Until_waits_for_any_target_while_the_duration_is_unknown()
    {
        var clock = Playing();
        Report(clock, Seconds(60), T0, TimeSpan.Zero);

        Assert.Equal(Seconds(940), clock.Until(Seconds(1000), T0));
    }

    [Fact]
    public void Until_includes_the_time_a_negative_offset_holds_the_position_at_zero()
    {
        var clock = Playing(Seconds(-5));
        Report(clock, Seconds(1), T0, Length);

        Assert.Equal(Seconds(14), clock.Until(Seconds(10), T0));
    }
}
