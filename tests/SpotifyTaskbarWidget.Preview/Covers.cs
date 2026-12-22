using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SpotifyTaskbarWidget.Preview;

// Made-up album covers.
internal static class Covers
{
    public static byte[] Sunset() => Draw(300, 300, drawing =>
    {
        drawing.DrawRectangle(Gradient("#2B1055", "#D53A6A", "#FFB36B"), null, new Rect(0, 0, 300, 300));
        drawing.DrawEllipse(Gradient("#FFF3B0", "#FF8C5A"), null, new Point(150, 150), 66, 66);
        drawing.DrawGeometry(Solid("#7A1F5C"), null, Geometry.Parse("M0,205 C60,160 110,215 165,190 C215,165 260,200 300,180 V300 H0 Z"));
        drawing.DrawGeometry(Solid("#3B1149"), null, Geometry.Parse("M0,245 C70,205 130,255 190,232 C235,215 270,245 300,232 V300 H0 Z"));
    });

    public static byte[] Arcs() => Draw(300, 300, drawing =>
    {
        drawing.DrawRectangle(Solid("#0E3B43"), null, new Rect(0, 0, 300, 300));
        string[] colors = ["#F4D06F", "#FF8811", "#9DD9D2", "#FFF8F0", "#392F5A"];
        for (var i = 0; i < colors.Length; i++)
            drawing.DrawEllipse(Solid(colors[i]), null, new Point(60, 260), 230 - i * 44, 230 - i * 44);
    });

    // Nearly white and wider than tall: the hardest case for the white glyph and for the crop.
    public static byte[] Pale() => Draw(480, 270, drawing =>
    {
        drawing.DrawRectangle(Gradient("#FDFCFB", "#E9E4F0"), null, new Rect(0, 0, 480, 270));
        drawing.DrawEllipse(Solid("#F6C6C9"), null, new Point(215, 120), 62, 62);
        drawing.DrawEllipse(Solid("#BFD7EA"), null, new Point(275, 155), 62, 62);
    });

    private static byte[] Draw(int width, int height, Action<DrawingContext> paint)
    {
        var visual = new DrawingVisual();
        using (var drawing = visual.RenderOpen()) paint(drawing);
        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(Stage.Pixels(visual, width, height, 96)) } };
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }

    private static SolidColorBrush Solid(string color) => new(Parse(color));

    private static LinearGradientBrush Gradient(params string[] colors)
    {
        var stops = colors.Select((color, index) => new GradientStop(Parse(color), index / (double)(colors.Length - 1)));
        return new LinearGradientBrush(new GradientStopCollection(stops), 90);
    }

    private static Color Parse(string color) => (Color)ColorConverter.ConvertFromString(color);
}
