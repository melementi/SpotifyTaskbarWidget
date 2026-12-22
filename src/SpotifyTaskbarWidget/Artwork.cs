using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SpotifyTaskbarWidget;

internal static class Artwork
{
    // A square brush of about size x size pixels, or null when the artwork cannot be decoded.
    public static Brush? Decode(byte[]? bytes, int size)
    {
        if (bytes is null || bytes.Length == 0) return null;

        try
        {
            using var stream = new MemoryStream(bytes, writable: false);
            // Only reads the header: the shorter side has to be known, because video thumbnails are not square.
            var header = BitmapFrame.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
            var wide = header.PixelWidth > header.PixelHeight;
            var shorter = Math.Min(header.PixelWidth, header.PixelHeight);
            stream.Position = 0;

            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            if (shorter > size && wide) image.DecodePixelHeight = size;
            else if (shorter > size) image.DecodePixelWidth = size;
            image.StreamSource = stream;
            image.EndInit();

            var brush = new ImageBrush(Detach(image)) { Stretch = Stretch.UniformToFill };
            RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
            brush.Freeze();
            return brush;
        }
        catch (Exception)
        {
            // Players can hand over artwork WPF cannot decode, and the decoder reports that with many
            // exception types; the song and lyrics still matter more.
            return null;
        }
    }

    // A decoded BitmapImage keeps its stream, and with it the whole encoded file; a copy of the pixels does not.
    private static BitmapSource Detach(BitmapSource image)
    {
        var converted = new FormatConvertedBitmap(image, PixelFormats.Pbgra32, null, 0);
        var stride = converted.PixelWidth * 4;
        var pixels = new byte[stride * converted.PixelHeight];
        converted.CopyPixels(pixels, stride, 0);
        var copy = BitmapSource.Create(
            converted.PixelWidth, converted.PixelHeight, 96, 96, PixelFormats.Pbgra32, null, pixels, stride);
        copy.Freeze();
        return copy;
    }
}
