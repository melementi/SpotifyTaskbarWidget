using System.IO;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SpotifyTaskbarWidget.Core;

namespace SpotifyTaskbarWidget.Preview;

// One real widget window without a taskbar or a player behind it, and a hand on the mouse.
internal sealed class Stage : IDisposable
{
    private const long WS_EX_LAYERED = 0x00080000;

    private const string Lyrics = """
        {"duration":214,"syncedLyrics":"[00:01.00]Paper lanterns drifting over the bay\n[00:05.00]Every window holds a different colour of light\n[03:00.00]And we were only passing through"}
        """;

    private static readonly string CacheFolder = Path.Combine(Path.GetTempPath(), "SpotifyTaskbarWidget.Preview", Guid.NewGuid().ToString("N"));

    public static readonly TrackSnapshot Track = new("Harbour Lights", "Juno Vale", TimeSpan.FromSeconds(214), Covers.Sunset());
    public static readonly PlaybackState Playing = new(true, true, true, true);
    public static readonly PlaybackState Paused = Playing with { IsPlaying = false };

    public Stage(double width = 690, AppConfig? config = null, TrackSnapshot? track = null, PlaybackState? playback = null, bool idle = false)
    {
        track ??= Track;
        var state = idle ? default : playback ?? Playing;
        Clock = new PositionClock(TimeSpan.Zero);
        var now = DateTimeOffset.UtcNow;
        Clock.SyncTimeline(new TimelineReport(TimeSpan.FromSeconds(78), track.Duration, now), now);
        Clock.SetPlayback(state.IsPlaying, 1, now);

        var http = new HttpClient(new Library()) { BaseAddress = new Uri("https://lyrics.invalid/") };
        Window = new WidgetWindow(
            config ?? new AppConfig(),
            Clock,
            new LyricsProvider(new LyricsCache(CacheFolder), new LrclibClient(http)),
            new PlayerCommands(
                () => Answer("previous"),
                play => Answer(play ? "play" : "pause"),
                () => Answer("next")),
            () => Log.Add("open"))
        {
            Width = width,
            Left = 60,
            Top = 300,
        };
        // The window starts in the colours of this computer.
        Theme.Apply(Light);
        // As the taskbar host does, so that clicks leave the focus where it is.
        Window.SourceInitialized += (_, _) =>
            NativeMethods.SetWindowLongPtr(new WindowInteropHelper(Window).Handle, NativeMethods.GWL_EXSTYLE, new IntPtr(NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE | WS_EX_LAYERED));
        if (!idle) Window.ShowTrack(track);
        Window.ShowPlayback(state);
        Release();
        MoveTo(2, 2);
        Window.Show();
    }

    public static bool Light { get; set; }

    public WidgetWindow Window { get; }

    public PositionClock Clock { get; }

    // What the widget asked for, in order.
    public List<string> Log { get; } = [];

    public Func<Task<bool>> Reply { get; set; } = () => Task.FromResult(true);

    public T Find<T>(string name) where T : class => (T)Window.FindName(name);

    // Long enough for the lyrics lookup and every animation to finish.
    public static Task SettleAsync() => Task.Delay(800);

    public void Hover(FrameworkElement element, double x = 0.5, double y = 0.5)
    {
        var point = element.PointToScreen(new Point(element.ActualWidth * x, element.ActualHeight * y));
        MoveTo((int)point.X, (int)point.Y);
    }

    public async Task ClickAsync(FrameworkElement element, double x = 0.5, double y = 0.5)
    {
        Hover(element, x, y);
        await Task.Delay(60);
        Press();
        await Task.Delay(60);
        Release();
        await Task.Delay(60);
    }

    public static void MoveTo(int x, int y) => SetCursorPos(x, y);

    public static void Press() => mouse_event(0x0002, 0, 0, 0, 0);

    public static void Release() => mouse_event(0x0004, 0, 0, 0, 0);

    public static void RightPress() => mouse_event(0x0008, 0, 0, 0, 0);

    public static void RightRelease() => mouse_event(0x0010, 0, 0, 0, 0);

    public static void AnnounceThemeChange(Window window) =>
        SendMessage(new WindowInteropHelper(window).Handle, 0x001A, 0, "ImmersiveColorSet");

    // The widget, and any popup it has open at its real distance, on a taskbar of the given colour.
    public BitmapSource Shoot(Color taskbar, double height = 48, params Control[] popups)
    {
        var scale = VisualTreeHelper.GetDpi(Window).DpiScaleX;
        var root = (FrameworkElement)Window.Content;
        var origin = root.PointToScreen(new Point());
        var visual = new DrawingVisual();
        using (var drawing = visual.RenderOpen())
        {
            var top = (height - 48) * scale;
            drawing.DrawRectangle(new SolidColorBrush(taskbar), null, new Rect(0, top, (Window.ActualWidth + 24) * scale, 48 * scale));
            DrawPixels(drawing, root, 12 * scale, top, scale);
            foreach (var popup in popups)
            {
                var offset = popup.PointToScreen(new Point()) - origin;
                DrawPixels(drawing, popup, 12 * scale + offset.X, top + offset.Y, scale);
            }
        }
        return Pixels(visual, (int)((Window.ActualWidth + 24) * scale), (int)(height * scale), 96);
    }

    public void Dispose()
    {
        Release();
        Window.Close();
    }

    public static BitmapSource Pixels(Visual visual, int width, int height, double dpi)
    {
        var target = new RenderTargetBitmap(width, height, dpi, dpi, PixelFormats.Pbgra32);
        target.Render(visual);
        target.Freeze();
        return target;
    }

    private static void DrawPixels(DrawingContext drawing, FrameworkElement element, double x, double y, double scale)
    {
        var width = (int)Math.Round(element.ActualWidth * scale);
        var height = (int)Math.Round(element.ActualHeight * scale);
        drawing.DrawImage(Pixels(element, width, height, 96 * scale), new Rect(Math.Round(x), Math.Round(y), width, height));
    }

    private Task<bool> Answer(string command)
    {
        Log.Add(command);
        return Reply();
    }

    private sealed class Library : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Lyrics) });
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint SendMessage(nint window, uint message, nint wParam, string lParam);

    [DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll")]
    private static extern void mouse_event(uint flags, int x, int y, uint data, nint extra);
}
