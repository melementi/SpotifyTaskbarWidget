using System.Text.Json;
using System.Text.Json.Serialization;

namespace SpotifyTaskbarWidget.Core;

public sealed record AppConfig(
    int LyricOffsetMs = 0,
    int MaxWidth = AppConfig.DefaultMaxWidth,
    bool ShowControls = true,
    bool ShowProgress = true)
{
    private const int DefaultMaxWidth = 690;
    // The widget hides itself below the lower bound.
    private const int SmallestMaxWidth = 200;
    private const int LargestMaxWidth = 4000;
    private const int LargestOffsetMs = 60_000;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        // Hand-edited files often quote numbers or leave a trailing comma; neither should reset every setting.
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
    };

    /// <summary>Every setting with its default, to start a settings file from.</summary>
    public static string DefaultJson =>
        JsonSerializer.Serialize(new AppConfig(), new JsonSerializerOptions(Json) { WriteIndented = true });

    public static AppConfig Load(string path)
    {
        if (!File.Exists(path)) return new AppConfig();

        try
        {
            var config = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(path), Json) ?? new AppConfig();
            return config with
            {
                LyricOffsetMs = Math.Clamp(config.LyricOffsetMs, -LargestOffsetMs, LargestOffsetMs),
                MaxWidth = config.MaxWidth > 0
                    ? Math.Clamp(config.MaxWidth, SmallestMaxWidth, LargestMaxWidth)
                    : DefaultMaxWidth,
            };
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            // A broken, locked or unreadable settings file must not stop the widget from starting.
            return new AppConfig();
        }
    }
}
