using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using SpotifyTaskbarWidget.Core;

namespace SpotifyTaskbarWidget;

// The commands behind the buttons; each reports whether the player accepted it.
internal sealed record PlayerCommands(Func<Task<bool>> Previous, Func<bool, Task<bool>> SetPlaying, Func<Task<bool>> Next);

public partial class WidgetWindow : Window
{
    private const int WM_SETTINGCHANGE = 0x001A;
    private const double TitleWidth = 180;
    private const double MinLyricsWidth = 136;

    // Spotify raises several events per track change, and the first can still carry the old duration.
    private static readonly TimeSpan LookupDelay = TimeSpan.FromMilliseconds(400);

    // Lands a tick just after a line's timestamp, so rounding never shows the old line again.
    private static readonly TimeSpan LineMargin = TimeSpan.FromMilliseconds(15);

    // The first event of a new track often comes without artwork. The old cover stays this long, so that
    // skipping fades from cover to cover instead of flashing the placeholder.
    private static readonly TimeSpan ArtworkGrace = TimeSpan.FromMilliseconds(700);

    // Spotify can report no title for a moment between songs. Without this pause the buttons would vanish and
    // come back, and a second click on "next" would land on the title.
    private static readonly TimeSpan GapGrace = TimeSpan.FromSeconds(1);

    // How long a click may show its result before the player has confirmed it.
    private static readonly TimeSpan ConfirmTime = TimeSpan.FromSeconds(2);

    private static readonly TimeSpan ProgressMinInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan ProgressMaxInterval = TimeSpan.FromMinutes(1);

    private readonly AppConfig config;
    private readonly PositionClock clock;
    private readonly LyricsProvider lyrics;
    private readonly PlayerCommands player;
    private readonly Action openSpotify;
    private readonly ToolTip coverToolTip;

    private readonly DispatcherTimer lyricTimer = new();
    private readonly DispatcherTimer progressTimer = new(DispatcherPriority.Background);
    private readonly DispatcherTimer artworkTimer = new() { Interval = ArtworkGrace };
    private readonly DispatcherTimer gapTimer = new() { Interval = GapGrace };

    private TrackSnapshot? track;
    private PlaybackState playback;

    // What the last click asked for, until the player confirms or refuses it.
    private bool? requestedPlaying;
    private int requests;
    private bool closed;

    private LyricTimeline? timeline;
    private string message = "";
    private LyricWindow shown;
    private string lyricsKey = "";
    private CancellationTokenSource? lookup;

    public event Action? ExitRequested;

    public WidgetWindow(AppConfig config, PositionClock clock, MediaWatcher watcher, LyricsProvider lyrics)
        : this(config, clock, lyrics, new PlayerCommands(watcher.PreviousAsync, watcher.SetPlayingAsync, watcher.NextAsync), OpenSpotify)
    {
        var host = new TaskbarHost(this, config.MaxWidth);
        SourceInitialized += (_, _) => host.Attach();
        host.ForegroundChanged += CloseMenu;
        watcher.TrackChanged += track => Dispatcher.InvokeAsync(() => ShowTrack(track));
        watcher.PlaybackChanged += state => Dispatcher.InvokeAsync(() => ShowPlayback(state));
    }

    // Everything except the taskbar and the media session, so that the preview can stand in for both.
    internal WidgetWindow(AppConfig config, PositionClock clock, LyricsProvider lyrics, PlayerCommands player, Action openSpotify)
    {
        Theme.ApplySystem();
        InitializeComponent();
        this.config = config;
        this.clock = clock;
        this.lyrics = lyrics;
        this.player = player;
        this.openSpotify = openSpotify;

        SourceInitialized += (_, _) => HwndSource.FromHwnd(new WindowInteropHelper(this).Handle)!.AddHook(OnMessage);
        IsVisibleChanged += (_, _) => OnVisibilityChanged();
        Closed += (_, _) => OnClosed();
        MouseEnter += (_, _) => ShowControls();
        MouseLeave += (_, _) => ShowControls();
        Details.SizeChanged += (_, _) => ArrangeColumns();
        // Its first layout comes after it is shown, and the timer depends on the width.
        Progress.SizeChanged += (_, _) => ShowProgress();

        lyricTimer.Tick += (_, _) => ShowLyrics();
        progressTimer.Tick += (_, _) => ShowProgress();
        artworkTimer.Tick += (_, _) =>
        {
            artworkTimer.Stop();
            Cover.ShowArt(null, animate: true);
        };
        gapTimer.Tick += (_, _) => EndTrack();
        clock.Changed += () => Dispatcher.InvokeAsync(() =>
        {
            ShowLyrics();
            ShowProgress();
        });

        PreviousButton.Click += (_, _) => _ = RunAsync(player.Previous);
        NextButton.Click += (_, _) => _ = RunAsync(player.Next);
        Cover.Click += (_, _) =>
        {
            if (CoverOpensSpotify) openSpotify();
            else _ = SetPlayingAsync(!IsPlayingShown);
        };
        Details.Click += (_, _) => openSpotify();

        Popups.AddToolTip(PreviousButton, "Previous");
        Popups.AddToolTip(NextButton, "Next");
        coverToolTip = Popups.AddToolTip(Cover);
        var titleToolTip = Popups.AddToolTip(TitlePanel);
        TitlePanel.ToolTipOpening += (_, args) =>
        {
            titleToolTip.Content = $"{TitleText.Text}\n{ArtistText.Text}";
            args.Handled = !IsTrimmed(TitleText) && !IsTrimmed(ArtistText);
        };

        OpenItem.Click += (_, _) => openSpotify();
        SettingsItem.Click += (_, _) => SettingsFile.Edit();
        ExitItem.Click += (_, _) => ExitRequested?.Invoke();
        Popups.AttachMenu(ContextMenu, this);

        ShowControls();
    }

    private bool CoverOpensSpotify => track is null || !config.ShowControls;

    private bool IsPlayingShown => requestedPlaying ?? playback.IsPlaying;

    // For the host, when the foreground window changes. Opening the menu is such a change itself.
    internal void CloseMenu()
    {
        if (!Popups.IsForeground(this)) ContextMenu.IsOpen = false;
    }

    internal void ShowTrack(TrackSnapshot? newTrack)
    {
        if (newTrack is null && track is not null && IsVisible)
        {
            if (!gapTimer.IsEnabled) gapTimer.Start();
            return;
        }
        gapTimer.Stop();

        // An update about the same song can come without its artwork; the cover that is known still belongs to it.
        if (newTrack is { Thumbnail: null } && newTrack.Title == track?.Title && newTrack.Artist == track.Artist)
            newTrack = newTrack with { Thumbnail = track.Thumbnail };
        track = newTrack;
        RenderTrack(animate: true);
    }

    private void EndTrack()
    {
        gapTimer.Stop();
        track = null;
        RenderTrack(animate: true);
    }

    internal void ShowPlayback(PlaybackState state)
    {
        playback = state;
        if (state.IsPlaying == requestedPlaying) requestedPlaying = null;
        ShowControls();
    }

    // Behind a fullscreen game nothing is drawn, looked up or scheduled; the latest state waits until the
    // widget can be seen again.
    private void OnVisibilityChanged()
    {
        if (!IsVisible)
        {
            if (gapTimer.IsEnabled) track = null;
            StopTimers();
            ContextMenu.IsOpen = false;
            // A lookup still under way starts over when the widget is back.
            if (timeline is null)
            {
                lookup?.Cancel();
                lyricsKey = "";
            }
            return;
        }

        RenderTrack(animate: false);
        ShowControls();
        ShowLyrics();
        ShowProgress();
    }

    private void OnClosed()
    {
        // Events already queued for this window still arrive, and must not start anything again.
        closed = true;
        StopTimers();
        lookup?.Cancel();
    }

    private void StopTimers()
    {
        lyricTimer.Stop();
        progressTimer.Stop();
        artworkTimer.Stop();
        gapTimer.Stop();
    }

    private void RenderTrack(bool animate)
    {
        if (closed || !IsVisible) return;

        ShowControls();
        if (track is null)
        {
            TitleText.Text = "Spotify not playing";
            ArtistText.Text = "";
            ArtistText.Visibility = Visibility.Collapsed;
            AutomationProperties.SetName(Details, "Open Spotify");
            artworkTimer.Stop();
            Cover.ShowArt(null, animate);
            lyricsKey = "";
            lookup?.Cancel();
            SetLyrics(null, "");
            ShowProgress();
            return;
        }

        TitleText.Text = track.Title;
        ArtistText.Text = track.Artist;
        ArtistText.Visibility = track.Artist.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        AutomationProperties.SetName(Details, $"{track.Title}, {track.Artist}. Open Spotify");

        if (track.Thumbnail is null && animate)
        {
            artworkTimer.Start();
        }
        else
        {
            artworkTimer.Stop();
            Cover.ShowArt(track.Thumbnail, animate);
        }

        var key = $"{track.Artist}|{track.Title}|{Math.Round(track.Duration.TotalSeconds)}";
        if (key == lyricsKey) return;

        lyricsKey = key;
        ShowProgress();
        _ = LoadLyricsAsync(new TrackQuery(track.Title, track.Artist, track.Duration));
    }

    private void ShowControls()
    {
        if (closed) return;

        var skips = track is not null && config.ShowControls ? Visibility.Visible : Visibility.Collapsed;
        PreviousButton.Visibility = skips;
        NextButton.Visibility = skips;
        PreviousButton.IsEnabled = playback.CanPrevious;
        NextButton.IsEnabled = playback.CanNext;

        var playing = IsPlayingShown;
        var action = CoverOpensSpotify ? "Open Spotify" : playing ? "Pause" : "Play";
        coverToolTip.Content = action;
        AutomationProperties.SetName(Cover, action);
        Cover.IsEnabled = CoverOpensSpotify || playback.CanToggle;
        Cover.Overlay =
            CoverOpensSpotify || !playback.CanToggle ? CoverOverlay.None
            : !playing ? CoverOverlay.Play
            : IsMouseOver ? CoverOverlay.Pause
            : CoverOverlay.None;
    }

    private static async Task RunAsync(Func<Task<bool>> command)
    {
        try
        {
            await command();
        }
        catch (Exception exception)
        {
            ErrorLog.Write("Controls", exception);
        }
    }

    private async Task SetPlayingAsync(bool play)
    {
        // The click shows at once; the player's own event can take a few hundred milliseconds.
        requestedPlaying = play;
        var request = ++requests;
        ShowControls();

        try
        {
            // An accepted command can still have no effect, so the real state wins in the end either way.
            if (await player.SetPlaying(play)) await Task.Delay(ConfirmTime);
        }
        catch (Exception exception)
        {
            ErrorLog.Write("Controls", exception);
        }

        if (request != requests) return;
        requestedPlaying = null;
        ShowControls();
    }

    private async Task LoadLyricsAsync(TrackQuery query)
    {
        lookup?.Cancel();
        lookup = new CancellationTokenSource();
        var ct = lookup.Token;
        SetLyrics(null, "");

        try
        {
            await Task.Delay(LookupDelay, ct);
            for (var attempt = 0; ; attempt++)
            {
                var result = await lyrics.GetAsync(query, ct);
                if (ct.IsCancellationRequested) return;

                switch (result.Status)
                {
                    // Older versions could cache a text without a single timed line.
                    case LyricsStatus.Synced when LrcParser.Parse(result.SyncedLyrics) is { Count: > 0 } lines:
                        SetLyrics(new LyricTimeline(lines), "");
                        return;
                    case LyricsStatus.Instrumental:
                        SetLyrics(null, "♪ Instrumental");
                        return;
                    case LyricsStatus.Synced or LyricsStatus.NotFound:
                        SetLyrics(null, "No synced lyrics");
                        return;
                }

                SetLyrics(null, "Lyrics unavailable");
                // Tried again while the same song is still on.
                if (LyricsRetry.DelayFor(attempt, result.RetryAfter) is not { } delay) return;
                await Task.Delay(delay, ct);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception)
        {
            // Nothing awaits this task, so an error would otherwise vanish and leave the lyrics blank.
            ErrorLog.Write("Lyrics", exception);
            if (!ct.IsCancellationRequested) SetLyrics(null, "Lyrics unavailable");
        }
    }

    private void SetLyrics(LyricTimeline? newTimeline, string newMessage)
    {
        timeline = newTimeline;
        message = newMessage;
        ShowLyrics();
    }

    private void ShowLyrics()
    {
        if (closed || !IsVisible) return;

        var now = DateTimeOffset.UtcNow;
        var position = clock.Now(now);
        ScheduleNextLine(position, now);

        var window = timeline is null ? new LyricWindow("", message, "") : timeline.At(position);
        if (window == shown) return;

        var lineChanged = window.Current != shown.Current;
        shown = window;
        PreviousText.Text = window.Previous;
        CurrentText.Text = window.Current;
        NextText.Text = window.Next;

        if (lineChanged && window.Current.Length > 0) Motion.Play(LyricsPanel, OpacityProperty, 0.3, 1, 180);
    }

    private void ScheduleNextLine(TimeSpan position, DateTimeOffset now)
    {
        lyricTimer.Stop();
        // Without room for the lyrics there is nothing to update.
        if (LyricsPanel.Visibility != Visibility.Visible) return;
        // While paused nothing moves; the clock's Changed event wakes the widget on resume or seek.
        if (timeline?.NextChangeAfter(position) is not { } next || clock.Until(next, now) is not { } wait) return;
        lyricTimer.Interval = wait + LineMargin;
        lyricTimer.Start();
    }

    private void ShowProgress()
    {
        progressTimer.Stop();
        if (closed || !IsVisible) return;

        var now = DateTimeOffset.UtcNow;
        if (!config.ShowProgress || track is null || clock.Progress(now) is not { } progress)
        {
            Progress.Visibility = Visibility.Collapsed;
            return;
        }

        Progress.Visibility = Visibility.Visible;
        Progress.Value = progress;

        // Zero while paused and at the end of the song; the clock's Changed event brings the timer back.
        var perSecond = (clock.Progress(now + TimeSpan.FromSeconds(1)) - progress) * Progress.ActualWidth;
        if (perSecond is not > 0) return;
        // Repainting for less than about a pixel and a half of movement would be invisible work.
        var seconds = Math.Clamp(1.5 / perSecond.Value, ProgressMinInterval.TotalSeconds, ProgressMaxInterval.TotalSeconds);
        progressTimer.Interval = TimeSpan.FromSeconds(seconds);
        progressTimer.Start();
    }

    // On a crowded taskbar the lyrics go first: a few letters of a line are worth less than a whole title.
    private void ArrangeColumns()
    {
        var showLyrics = Details.ActualWidth >= TitleWidth + MinLyricsWidth;
        var changed = showLyrics != (LyricsPanel.Visibility == Visibility.Visible);
        if (!changed) return;

        LyricsPanel.Visibility = showLyrics ? Visibility.Visible : Visibility.Collapsed;
        TitleColumn.Width = showLyrics ? new GridLength(TitleWidth) : new GridLength(1, GridUnitType.Star);
        LyricsColumn.Width = showLyrics ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        ShowLyrics();
    }

    private static bool IsTrimmed(TextBlock block)
    {
        var copy = new TextBlock
        {
            Text = block.Text,
            FontFamily = block.FontFamily,
            FontSize = block.FontSize,
            FontWeight = block.FontWeight,
        };
        copy.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return copy.DesiredSize.Width > block.ActualWidth + 0.5;
    }

    private static void OpenSpotify()
    {
        try
        {
            // The spotify: protocol is registered by both the Microsoft Store and the spotify.com installer.
            Process.Start(new ProcessStartInfo("spotify:") { UseShellExecute = true })?.Dispose();
        }
        catch (Win32Exception)
        {
            // Spotify is not installed; there is nothing to open.
        }
    }

    private IntPtr OnMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == WM_SETTINGCHANGE && lParam != IntPtr.Zero && Marshal.PtrToStringUni(lParam) == "ImmersiveColorSet")
            Theme.ApplySystem();
        return IntPtr.Zero;
    }
}
