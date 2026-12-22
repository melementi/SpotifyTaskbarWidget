using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SpotifyTaskbarWidget.Core;

namespace SpotifyTaskbarWidget.Preview;

internal static class Sheets
{
    private const double StripWidth = 640;

    private static readonly TrackSnapshot LongTrack = Stage.Track with
    {
        Title = "The Long Way Back to the Lighthouse (Midnight Version)",
        Artist = "Marlow & the Quiet Engines, Odette Finch",
        Thumbnail = Covers.Arcs(),
    };

    public static async Task<int> DrawAsync(string folder)
    {
        Directory.CreateDirectory(folder);
        foreach (var light in new[] { false, true })
        {
            Stage.Light = light;
            Save(Path.Combine(folder, light ? "light-states.png" : "dark-states.png"), light, await StatesAsync(Taskbar(light)));
        }

        Stage.Light = false;
        var shots = new List<(string, BitmapSource)>();
        foreach (var width in new[] { 200, 300, 450, 690 })
        {
            shots.Add(($"{width} DIP", await ShootAsync(new Stage(width), false)));
            shots.Add(($"{width} DIP, long title", await ShootAsync(new Stage(width, track: LongTrack, playback: Stage.Paused), false)));
        }
        Save(Path.Combine(folder, "widths.png"), false, shots);
        return 0;
    }

    private static async Task<List<(string, BitmapSource)>> StatesAsync(Color taskbar)
    {
        var light = taskbar.R > 128;
        var next = (Stage stage) => stage.Find<FrameworkElement>("NextButton");
        var cover = (Stage stage) => stage.Find<FrameworkElement>("Cover");
        var pale = Stage.Track with { Title = "Soft Focus", Artist = "Ines Aubrey", Thumbnail = Covers.Pale() };

        return
        [
            ("Playing", await ShootAsync(new Stage(StripWidth), light)),
            ("Playing, pointer on the widget", await ShootAsync(new Stage(StripWidth), light, stage => stage.Hover(stage.Find<FrameworkElement>("TitlePanel")))),
            ("Pointer on the cover", await ShootAsync(new Stage(StripWidth), light, stage => stage.Hover(cover(stage)))),
            ("Pointer on next", await ShootAsync(new Stage(StripWidth), light, stage => stage.Hover(next(stage)))),
            ("Next pressed", await ShootAsync(new Stage(StripWidth), light, async stage =>
            {
                stage.Hover(next(stage));
                await Task.Delay(60);
                Stage.Press();
            })),
            ("Paused", await ShootAsync(new Stage(StripWidth, playback: Stage.Paused), light)),
            ("Paused, pale widescreen artwork", await ShootAsync(new Stage(StripWidth, track: pale, playback: Stage.Paused), light)),
            ("Previous not available", await ShootAsync(new Stage(StripWidth, playback: Stage.Playing with { CanPrevious = false }), light)),
            ("No artwork", await ShootAsync(new Stage(StripWidth, track: Stage.Track with { Thumbnail = null }), light)),
            ("Nothing playing", await ShootAsync(new Stage(StripWidth, idle: true), light)),
            ("showControls: false", await ShootAsync(new Stage(StripWidth, new AppConfig(ShowControls: false)), light)),
            ("showProgress: false", await ShootAsync(new Stage(StripWidth, new AppConfig(ShowProgress: false)), light)),
            ("Tooltip", await ShootToolTipAsync(new Stage(StripWidth), light, "NextButton")),
            ("Tooltip of a trimmed title", await ShootToolTipAsync(new Stage(StripWidth, track: LongTrack), light, "TitlePanel")),
            ("Menu", await ShootMenuAsync(new Stage(StripWidth), light)),
        ];
    }

    private static Task<BitmapSource> ShootAsync(Stage stage, bool light, Action<Stage>? prepare = null) =>
        ShootAsync(stage, light, stage =>
        {
            prepare?.Invoke(stage);
            return Task.CompletedTask;
        });

    private static async Task<BitmapSource> ShootAsync(Stage stage, bool light, Func<Stage, Task> prepare)
    {
        using (stage)
        {
            await Task.Delay(200);
            await prepare(stage);
            await Stage.SettleAsync();
            return stage.Shoot(Taskbar(light));
        }
    }

    private static async Task<BitmapSource> ShootToolTipAsync(Stage stage, bool light, string owner)
    {
        using (stage)
        {
            await Stage.SettleAsync();
            var element = stage.Find<FrameworkElement>(owner);
            stage.Hover(element);
            await Task.Delay(1200);
            return stage.Shoot(Taskbar(light), 116, (ToolTip)element.ToolTip);
        }
    }

    private static async Task<BitmapSource> ShootMenuAsync(Stage stage, bool light)
    {
        using (stage)
        {
            await Stage.SettleAsync();
            stage.Hover(stage.Find<FrameworkElement>("TitlePanel"));
            await Task.Delay(100);
            Stage.RightPress();
            Stage.RightRelease();
            await Task.Delay(500);
            var menu = stage.Window.ContextMenu;
            stage.Hover((FrameworkElement)menu.Items[1]);
            await Task.Delay(300);
            return stage.Shoot(Taskbar(light), 190, menu);
        }
    }

    private static Color Taskbar(bool light) => light ? Color.FromRgb(0xEE, 0xF1, 0xF6) : Color.FromRgb(0x1C, 0x1C, 0x1E);

    private static void Save(string path, bool light, List<(string Label, BitmapSource Image)> shots)
    {
        const double margin = 40, labelHeight = 34, gap = 26;
        var ink = new SolidColorBrush(light ? Color.FromRgb(0x5B, 0x64, 0x72) : Color.FromRgb(0xA9, 0xAF, 0xBC));
        var width = shots.Max(shot => shot.Image.PixelWidth) + 2 * margin;
        var height = shots.Sum(shot => shot.Image.PixelHeight + labelHeight + gap) + 2 * margin - gap;

        var visual = new DrawingVisual();
        using (var drawing = visual.RenderOpen())
        {
            drawing.DrawRectangle(new SolidColorBrush(light ? Color.FromRgb(0xC9, 0xD3, 0xE0) : Color.FromRgb(0x3A, 0x3F, 0x4D)), null, new Rect(0, 0, width, height));
            var y = margin;
            foreach (var (label, image) in shots)
            {
                drawing.DrawText(
                    new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 20, ink, 1),
                    new Point(margin, y));
                y += labelHeight;
                drawing.DrawImage(image, new Rect(margin, y, image.PixelWidth, image.PixelHeight));
                y += image.PixelHeight + gap;
            }
        }

        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(Stage.Pixels(visual, (int)width, (int)height, 96)) } };
        using var file = File.Create(path);
        encoder.Save(file);
        Console.WriteLine(path);
    }
}
