using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Threading;
using SpotifyTaskbarWidget.Core;

namespace SpotifyTaskbarWidget.Preview;

internal static class ClickChecks
{
    private static int failures;

    public static async Task<int> RunAsync()
    {
        await CheckAsync("Each button sends its command and nothing opens Spotify", null, "previous,pause,next", async stage =>
        {
            await stage.ClickAsync(Previous(stage));
            await stage.ClickAsync(Cover(stage));
            await stage.ClickAsync(Next(stage));
        });

        await CheckAsync("A disabled button swallows the click", Stage.Playing with { CanPrevious = false, CanNext = false }, "", async stage =>
        {
            await stage.ClickAsync(Previous(stage));
            await stage.ClickAsync(Next(stage));
        });

        await CheckAsync("The cover does nothing while play/pause is not available", Stage.Playing with { CanToggle = false }, "",
            stage => stage.ClickAsync(Cover(stage)));

        await CheckAsync("The space around the buttons does nothing", null, "", async stage =>
        {
            await stage.ClickAsync(Cover(stage), y: -0.1);
            await stage.ClickAsync(Cover(stage), x: 1.05);
        });

        await CheckAsync("Title and lyrics open Spotify", null, "open,open", async stage =>
        {
            await stage.ClickAsync(Title(stage));
            await stage.ClickAsync(stage.Find<FrameworkElement>("LyricsPanel"));
        });

        await CheckAsync("A drag that ends on the title opens nothing", null, "", async stage =>
        {
            await DragAsync(stage, () => Stage.MoveTo(20, 20), () => stage.Hover(Title(stage)));
            await DragAsync(stage, () => stage.Hover(Cover(stage)), () => stage.Hover(Title(stage)));
            await DragAsync(stage, () => stage.Hover(Title(stage)), () => stage.Hover(Next(stage)));
        });

        await CheckAsync("Without a player the tile opens Spotify", null, "open", stage => stage.ClickAsync(Cover(stage)), new Stage(idle: true));

        await CheckAsync("Without controls the cover opens Spotify", null, "open", stage => stage.ClickAsync(Cover(stage)),
            new Stage(config: new AppConfig(ShowControls: false)));

        await CheckAsync("A double click asks for pause, then play", null, "pause,play", async stage =>
        {
            stage.Hover(Cover(stage));
            for (var i = 0; i < 2; i++)
            {
                Stage.Press();
                Stage.Release();
            }
            await Task.Delay(100);
        });

        await CheckAsync("The glyph flips before the player answers and returns when it refuses", null, "pause", async stage =>
        {
            var answer = new TaskCompletionSource<bool>();
            stage.Reply = () => answer.Task;
            await stage.ClickAsync(Cover(stage));
            Expect(OverlayOf(stage) == CoverOverlay.Play, "shows play at once");
            answer.SetResult(false);
            await Task.Delay(50);
            Expect(OverlayOf(stage) == CoverOverlay.Pause, "shows pause again");
        });

        await CheckAsync("A command that throws restores the glyph too", null, "pause", async stage =>
        {
            stage.Reply = () => throw new InvalidOperationException("Preview: expected failure");
            await stage.ClickAsync(Cover(stage));
            await Task.Delay(50);
            Expect(OverlayOf(stage) == CoverOverlay.Pause, "shows pause again");
        });

        await CheckAsync("The menu opens on a right click and never stays behind", null, "", async stage =>
        {
            var menu = stage.Window.ContextMenu;
            var other = new Window { Left = 60, Top = 500, Width = 200, Height = 100, Title = "Another application" };
            other.Show();
            await Task.Delay(300);

            await OpenMenuAsync();
            stage.Window.CloseMenu();
            Expect(menu.IsOpen, "opening it does not count as a foreground change");
            Stage.MoveTo(20, 20);
            await Task.Delay(100);
            Stage.Press();
            Stage.Release();
            await Task.Delay(300);
            Expect(!menu.IsOpen, "closes on a click elsewhere");
            Expect(other.IsActive, "and gives the focus back");

            await OpenMenuAsync();
            other.Activate();
            stage.Window.CloseMenu();
            await Task.Delay(300);
            Expect(!menu.IsOpen, "closes when another window comes to the front");

            await OpenMenuAsync();
            stage.Window.Visibility = Visibility.Hidden;
            await Task.Delay(300);
            Expect(!menu.IsOpen, "closes with the widget");
            other.Close();

            async Task OpenMenuAsync()
            {
                stage.Hover(Title(stage));
                await Task.Delay(100);
                Stage.RightPress();
                await Task.Delay(100);
                // Wine activates a clicked window even with WS_EX_NOACTIVATE; Windows leaves the other one active.
                other.Activate();
                Stage.RightRelease();
                await Task.Delay(400);
                Expect(menu.IsOpen, "opens on a right click");
            }
        });

        await CheckAsync("The menu opens Spotify", null, "open", async stage =>
        {
            stage.Hover(Title(stage));
            await Task.Delay(100);
            Stage.RightPress();
            Stage.RightRelease();
            await Task.Delay(400);
            await stage.ClickAsync((FrameworkElement)stage.Window.ContextMenu.Items[0]);
            await Task.Delay(300);
        });

        await CheckAsync("Artwork follows the song", null, "", async stage =>
        {
            var art = (System.Windows.Controls.Border)stage.Find<CoverButton>("Cover").FindName("NewArt");
            var first = art.Background;
            stage.Window.ShowTrack(Stage.Track with { Thumbnail = (byte[])Stage.Track.Thumbnail!.Clone() });
            Expect(art.Background == first, "equal bytes are not decoded again");
            stage.Window.ShowTrack(Stage.Track with { Thumbnail = null });
            await Task.Delay(1000);
            Expect(art.Background == first, "an update without artwork keeps the cover");
            stage.Window.ShowTrack(Stage.Track with { Thumbnail = Covers.Arcs() });
            Expect(art.Background != first && art.Background is not null, "new artwork for the same song shows");
            var second = art.Background;
            stage.Window.ShowTrack(Stage.Track with { Title = "Soft Focus", Thumbnail = null });
            await Task.Delay(300);
            Expect(art.Background == second, "the old cover stays for a moment on a new song");
            await Task.Delay(900);
            Expect(art.Background is null, "and then gives way to the placeholder");
        });

        await CheckAsync("A cover that arrives while the last one fades out stays", null, "", async stage =>
        {
            var cover = stage.Find<CoverButton>("Cover");
            var art = (System.Windows.Controls.Border)cover.FindName("NewArt");
            var lost = 0;
            for (var delay = 140; delay <= 240; delay += 5)
            {
                cover.ShowArt(null, animate: true);
                await Task.Delay(delay);
                cover.ShowArt(Covers.Arcs(), animate: true);
                await Task.Delay(280);
                if (art.Background is null) lost++;
            }
            Expect(lost == 0, $"{lost} covers lost");
        });

        await CheckAsync("The buttons stay put while the title is blank between songs", null, "next,next", async stage =>
        {
            await stage.ClickAsync(Next(stage));
            stage.Window.ShowTrack(null);
            await stage.ClickAsync(Next(stage));
            stage.Window.ShowTrack(Stage.Track with { Title = "Soft Focus" });
            await Task.Delay(1200);
            Expect(Next(stage).IsVisible, "still there after the new song");
            stage.Window.ShowTrack(null);
            await Task.Delay(1200);
            Expect(!Next(stage).IsVisible, "gone once the player stays silent");
        });

        await CheckAsync("Nothing animates at rest, and nothing is drawn while hidden", null, "", async stage =>
        {
            stage.Hover(Next(stage));
            await Stage.SettleAsync();
            Stage.MoveTo(20, 20);
            await Stage.SettleAsync();
            var frames = await CountFramesAsync(stage, TimeSpan.FromSeconds(3));
            Expect(frames <= 6, $"3 seconds at rest take {frames} frames");

            stage.Window.Visibility = Visibility.Hidden;
            stage.Window.ShowTrack(Stage.Track with { Title = "Soft Focus" });
            stage.Window.ShowPlayback(Stage.Paused);
            Expect(TitleOf(stage) == "Harbour Lights", "hidden: the title waits");
            stage.Window.Visibility = Visibility.Visible;
            Expect(TitleOf(stage) == "Soft Focus", "visible: it catches up");
            Expect(OverlayOf(stage) == CoverOverlay.Play, "visible: the paused state shows");
        });

        await CheckAsync("A Windows theme change recolours the widget", null, "", stage =>
        {
            var system = Color();
            Theme.Apply(true);
            var light = Color();
            Theme.Apply(false);
            var other = system == light ? false : true;
            Theme.Apply(other);
            Expect(Color() != system, "starts in the wrong colour");
            Stage.AnnounceThemeChange(stage.Window);
            Expect(Color() == system, "follows Windows");
            return Task.CompletedTask;

            string Color() => stage.Window.Foreground.ToString();
        });

        await CheckAsync("Events after closing are ignored", null, "", stage =>
        {
            stage.Window.Close();
            stage.Window.ShowTrack(null);
            stage.Window.ShowPlayback(Stage.Paused);
            stage.Clock.SetPlayback(false, 1, DateTimeOffset.UtcNow);
            return Task.CompletedTask;
        });

        CheckSettingsFile();

        Console.WriteLine(failures == 0 ? "All passed" : $"{failures} failed");
        return failures;
    }

    private static void CheckSettingsFile()
    {
        Console.WriteLine("Edit settings starts from a complete file and never overwrites one");
        var path = Path.Combine(Path.GetTempPath(), "SpotifyTaskbarWidget.Preview", Guid.NewGuid().ToString("N"), "config.json");
        SettingsFile.EnsureExists(path);
        var text = File.ReadAllText(path);
        Expect(typeof(AppConfig).GetProperties(BindingFlags.Public | BindingFlags.Instance).All(setting => text.Contains($"\"{setting.Name}\"", StringComparison.OrdinalIgnoreCase)), "holds every setting");
        Expect(AppConfig.Load(path) == new AppConfig(), "loads as the defaults");
        File.WriteAllText(path, "{}");
        SettingsFile.EnsureExists(path);
        Expect(File.ReadAllText(path) == "{}", "keeps an existing file");
    }

    private static async Task CheckAsync(string name, PlaybackState? playback, string expected, Func<Stage, Task> act, Stage? prepared = null)
    {
        Console.WriteLine(name);
        using var stage = prepared ?? new Stage(playback: playback);
        await Stage.SettleAsync();
        await act(stage);
        var actual = string.Join(',', stage.Log);
        Expect(actual == expected, $"asked for [{expected}]" + (actual == expected ? "" : $", got [{actual}]"));
    }

    private static void Expect(bool condition, string what)
    {
        if (!condition) failures++;
        Console.WriteLine($"  {(condition ? "ok  " : "FAIL")} {what}");
    }

    private static async Task DragAsync(Stage stage, Action from, Action to)
    {
        from();
        await Task.Delay(60);
        Stage.Press();
        await Task.Delay(60);
        to();
        await Task.Delay(60);
        Stage.Release();
        await Task.Delay(60);
    }

    // A running animation asks for a frame about 30 times a second.
    private static async Task<int> CountFramesAsync(Stage stage, TimeSpan time)
    {
        var frames = 0;
        DispatcherHookEventHandler count = (_, args) =>
        {
            if (args.Operation.Priority == DispatcherPriority.Render) frames++;
        };
        stage.Window.Dispatcher.Hooks.OperationCompleted += count;
        await Task.Delay(time);
        stage.Window.Dispatcher.Hooks.OperationCompleted -= count;
        return frames;
    }

    private static FrameworkElement Previous(Stage stage) => stage.Find<FrameworkElement>("PreviousButton");

    private static FrameworkElement Next(Stage stage) => stage.Find<FrameworkElement>("NextButton");

    private static FrameworkElement Cover(Stage stage) => stage.Find<FrameworkElement>("Cover");

    private static FrameworkElement Title(Stage stage) => stage.Find<FrameworkElement>("TitlePanel");

    private static string TitleOf(Stage stage) => stage.Find<System.Windows.Controls.TextBlock>("TitleText").Text;

    private static CoverOverlay OverlayOf(Stage stage) => stage.Find<CoverButton>("Cover").Overlay;
}
