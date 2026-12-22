using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace SpotifyTaskbarWidget;

// The colours of everything the widget draws. They live in the application's resources because the menu and
// the tooltips are separate windows that must change together with the widget.
internal static class Theme
{
    private static readonly ResourceDictionary Dark = Palette(
        ("Ink", "#FFFFFFFF"),
        ("InkSecondary", "#B8FFFFFF"),
        ("InkTertiary", "#80FFFFFF"),
        ("Plate", "#24FFFFFF"),
        ("Tile", "#1AFFFFFF"),
        ("TileInk", "#8CFFFFFF"),
        ("Hairline", "#1AFFFFFF"),
        ("ProgressTrack", "#26FFFFFF"),
        ("ProgressFill", "#B3FFFFFF"),
        ("PopupBackground", "#FF2C2C2C"),
        ("PopupBorder", "#FF454545"),
        ("PopupInk", "#FFFFFFFF"),
        ("PopupPlate", "#14FFFFFF"));

    private static readonly ResourceDictionary Light = Palette(
        ("Ink", "#FF1A1A1A"),
        ("InkSecondary", "#B0000000"),
        ("InkTertiary", "#8C000000"),
        ("Plate", "#1F000000"),
        ("Tile", "#12000000"),
        ("TileInk", "#80000000"),
        ("Hairline", "#1F000000"),
        ("ProgressTrack", "#26000000"),
        ("ProgressFill", "#B3000000"),
        ("PopupBackground", "#FFF9F9F9"),
        ("PopupBorder", "#FFD6D6D6"),
        ("PopupInk", "#FF1A1A1A"),
        ("PopupPlate", "#0F000000"));

    private static ResourceDictionary? applied;

    public static void ApplySystem() => Apply(Registry.GetValue(
        @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
        "SystemUsesLightTheme",
        0) is 1);

    public static void Apply(bool light)
    {
        var palette = light ? Light : Dark;
        // Windows announces one theme change several times over.
        if (palette == applied) return;

        // Added before the old one goes, so no lookup in between finds nothing.
        var merged = Application.Current.Resources.MergedDictionaries;
        merged.Add(palette);
        if (applied is not null) merged.Remove(applied);
        applied = palette;
    }

    private static ResourceDictionary Palette(params (string Key, string Color)[] colors)
    {
        var palette = new ResourceDictionary();
        foreach (var (key, color) in colors)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
            brush.Freeze();
            palette.Add(key, brush);
        }
        return palette;
    }
}
