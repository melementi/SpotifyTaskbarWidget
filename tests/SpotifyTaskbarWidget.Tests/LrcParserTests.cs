using SpotifyTaskbarWidget.Core;

namespace SpotifyTaskbarWidget.Tests;

public class LrcParserTests
{
    [Fact]
    public void Parses_timestamped_lines()
    {
        var lines = LrcParser.Parse("[00:12.50] Hello\n[01:02.03] World");

        var expected = new[]
        {
            new LyricLine(TimeSpan.FromSeconds(12.5), "Hello"),
            new LyricLine(new TimeSpan(0, 0, 1, 2, 30), "World"),
        };
        Assert.Equal(expected, lines);
    }

    [Fact]
    public void Line_with_several_timestamps_yields_one_entry_per_timestamp()
    {
        var lines = LrcParser.Parse("[00:20.00][00:10.00] Chorus");

        var expected = new[]
        {
            new LyricLine(TimeSpan.FromSeconds(10), "Chorus"),
            new LyricLine(TimeSpan.FromSeconds(20), "Chorus"),
        };
        Assert.Equal(expected, lines);
    }

    [Fact]
    public void Skips_metadata_and_malformed_lines()
    {
        var lines = LrcParser.Parse("[ar:Someone]\nno timestamp\n[xx:yy] bad\n[00:01.00] ok");

        var only = Assert.Single(lines);
        Assert.Equal("ok", only.Text);
    }

    [Fact]
    public void Empty_text_becomes_a_note_symbol()
    {
        var only = Assert.Single(LrcParser.Parse("[00:05.00]"));

        Assert.Equal("♪", only.Text);
    }

    [Fact]
    public void Sorts_out_of_order_lines()
    {
        var lines = LrcParser.Parse("[00:30.00] C\n[00:10.00] A\n[00:20.00] B");

        Assert.Equal(new[] { "A", "B", "C" }, lines.Select(line => line.Text));
    }

    [Fact]
    public void Handles_windows_line_endings()
    {
        var lines = LrcParser.Parse("[00:01.00] A\r\n[00:02.00] B");

        Assert.Equal(new[] { "A", "B" }, lines.Select(line => line.Text));
    }

    [Fact]
    public void Accepts_three_digit_and_missing_fractions()
    {
        var lines = LrcParser.Parse("[00:01.123] A\n[00:05] B");

        Assert.Equal(new TimeSpan(0, 0, 0, 1, 123), lines[0].Time);
        Assert.Equal(TimeSpan.FromSeconds(5), lines[1].Time);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Null_or_empty_input_gives_no_lines(string? lrc)
    {
        Assert.Empty(LrcParser.Parse(lrc));
    }

    [Fact]
    public void Non_ascii_digits_are_skipped_instead_of_throwing()
    {
        var lines = LrcParser.Parse("[\u0660\u0660:\u0660\u0661.00] Arabic\n[\uFF10\uFF11:00] Wide\n[00:02.00] ok");

        Assert.Equal("ok", Assert.Single(lines).Text);
    }

    [Theory]
    [InlineData("[offset:+500]", 9500)]
    [InlineData("[offset:500]", 9500)]
    [InlineData("[offset: -500 ]", 10500)]
    [InlineData("[OFFSET:+500]", 9500)]
    [InlineData("[offset:abc]", 10000)]
    [InlineData("[offset:99999999999999999999]", 10000)]
    public void Offset_tag_shifts_every_line(string tag, int expectedMs)
    {
        var only = Assert.Single(LrcParser.Parse($"{tag}\r\n[00:10.00] A"));

        Assert.Equal(TimeSpan.FromMilliseconds(expectedMs), only.Time);
    }

    [Fact]
    public void Offset_never_moves_a_line_before_the_start()
    {
        var lines = LrcParser.Parse("[00:01.00] A\n[00:02.00] B\n[offset:+5000]");

        Assert.Equal(new[] { new LyricLine(TimeSpan.Zero, "A"), new LyricLine(TimeSpan.Zero, "B") }, lines);
    }

    [Theory]
    [InlineData("[00:12.00] <00:12.00> Hello <00:12.50> world <00:13.00>", "Hello world")]
    [InlineData("[00:12.00]<00:12.00>Hel<00:12.50>lo", "Hello")]
    [InlineData("[00:12.00] <00:12.00>", "♪")]
    [InlineData("[00:12.00] I <3 you", "I <3 you")]
    public void Word_stamps_are_stripped(string lrc, string expected)
    {
        Assert.Equal(expected, Assert.Single(LrcParser.Parse(lrc)).Text);
    }

    [Fact]
    public void Lines_sharing_a_timestamp_are_merged_in_file_order()
    {
        var lines = LrcParser.Parse("[00:10.00] Original\n[00:20.00] Next\n[00:10.00] Translation");

        Assert.Equal(new[] { "Original / Translation", "Next" }, lines.Select(line => line.Text));
    }

    [Theory]
    [InlineData("[00:10.00] Same\n[00:10.00] Same", "Same")]
    [InlineData("[00:10.00][00:10.00] Same", "Same")]
    [InlineData("[00:10.00]\n[00:10.00] Words", "Words")]
    [InlineData("[00:10.00] Words\n[00:10.00] ♪", "Words")]
    [InlineData("[00:10.00]\n[00:10.00] ♪", "♪")]
    public void Merging_drops_duplicates_and_fillers(string lrc, string expected)
    {
        Assert.Equal(expected, Assert.Single(LrcParser.Parse(lrc)).Text);
    }

    [Theory]
    [InlineData("[00:01.00] Line", true)]
    [InlineData("[ar:X]\r\n  [00:01] Line", true)]
    [InlineData("[ar:X]\nwords [00:01.00]", false)]
    [InlineData("plain words", false)]
    [InlineData("  ", false)]
    [InlineData(null, false)]
    public void HasLines_agrees_with_Parse(string? lrc, bool expected)
    {
        Assert.Equal(expected, LrcParser.HasLines(lrc));
        Assert.Equal(expected, LrcParser.Parse(lrc).Count > 0);
    }
}
