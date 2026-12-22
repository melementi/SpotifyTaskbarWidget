using SpotifyTaskbarWidget.Core;

namespace SpotifyTaskbarWidget.Tests;

public sealed class AppConfigTests : IDisposable
{
    private readonly string path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".json");

    public void Dispose() => File.Delete(path);

    [Fact]
    public void Missing_file_gives_defaults()
    {
        Assert.Equal(new AppConfig(0, 690), AppConfig.Load(path));
    }

    [Fact]
    public void Reads_both_values()
    {
        File.WriteAllText(path, """{ "lyricOffsetMs": -250, "maxWidth": 500 }""");

        Assert.Equal(new AppConfig(-250, 500), AppConfig.Load(path));
    }

    [Fact]
    public void Missing_property_keeps_its_default()
    {
        File.WriteAllText(path, """{ "lyricOffsetMs": 300 }""");

        Assert.Equal(new AppConfig(300, 690), AppConfig.Load(path));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-50)]
    public void Non_positive_max_width_falls_back_to_default(int maxWidth)
    {
        File.WriteAllText(path, $$"""{ "lyricOffsetMs": 100, "maxWidth": {{maxWidth}} }""");

        Assert.Equal(new AppConfig(100, 690), AppConfig.Load(path));
    }

    [Fact]
    public void Quoted_numbers_comments_and_trailing_commas_are_accepted()
    {
        File.WriteAllText(path, """
            {
              // show lyrics a little early
              "lyricOffsetMs": "300",
              "maxWidth": "500",
            }
            """);

        Assert.Equal(new AppConfig(300, 500), AppConfig.Load(path));
    }

    [Fact]
    public void Wrong_value_type_gives_defaults()
    {
        File.WriteAllText(path, """{ "lyricOffsetMs": true }""");

        Assert.Equal(new AppConfig(0, 690), AppConfig.Load(path));
    }

    [Fact]
    public void Locked_file_gives_defaults()
    {
        File.WriteAllText(path, """{ "lyricOffsetMs": 300 }""");
        using var locked = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        Assert.Equal(new AppConfig(0, 690), AppConfig.Load(path));
    }

    [Fact]
    public void Corrupt_file_gives_defaults()
    {
        File.WriteAllText(path, "{ lyricOffsetMs: oops");

        Assert.Equal(new AppConfig(0, 690), AppConfig.Load(path));
    }

    [Theory]
    [InlineData(1, 200)]
    [InlineData(199, 200)]
    [InlineData(200, 200)]
    [InlineData(100000, 4000)]
    public void Max_width_is_clamped(int written, int expected)
    {
        File.WriteAllText(path, $$"""{ "maxWidth": {{written}} }""");

        Assert.Equal(expected, AppConfig.Load(path).MaxWidth);
    }

    [Theory]
    [InlineData(-10_000_000, -60_000)]
    [InlineData(10_000_000, 60_000)]
    [InlineData(-60_000, -60_000)]
    public void Lyric_offset_is_clamped(int written, int expected)
    {
        File.WriteAllText(path, $$"""{ "lyricOffsetMs": {{written}} }""");

        Assert.Equal(expected, AppConfig.Load(path).LyricOffsetMs);
    }

    [Fact]
    public void Controls_and_progress_are_shown_unless_turned_off()
    {
        Assert.True(new AppConfig().ShowControls);
        Assert.True(new AppConfig().ShowProgress);
        File.WriteAllText(path, """{ "showControls": false, "showProgress": false }""");

        var config = AppConfig.Load(path);

        Assert.False(config.ShowControls);
        Assert.False(config.ShowProgress);
    }

    [Fact]
    public void Default_json_lists_every_key_and_round_trips()
    {
        var json = AppConfig.DefaultJson.ReplaceLineEndings("\n");
        File.WriteAllText(path, json);

        Assert.Equal(new AppConfig(), AppConfig.Load(path));
        Assert.Equal("""
            {
              "lyricOffsetMs": 0,
              "maxWidth": 690,
              "showControls": true,
              "showProgress": true
            }
            """.ReplaceLineEndings("\n"), json);
    }
}
