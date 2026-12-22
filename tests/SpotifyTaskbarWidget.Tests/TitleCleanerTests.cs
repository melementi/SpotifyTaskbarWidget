using SpotifyTaskbarWidget.Core;

namespace SpotifyTaskbarWidget.Tests;

public class TitleCleanerTests
{
    [Theory]
    [InlineData("Yellow - Remastered 2011", "Yellow")]
    [InlineData("Song (feat. Someone)", "Song")]
    [InlineData("Song [Live]", "Song")]
    [InlineData("Song (Live) - 2019 Mix", "Song")]
    [InlineData("Song", "Song")]
    [InlineData("(Intro)", "(Intro)")]
    public void Clean_removes_suffixes(string title, string expected)
    {
        Assert.Equal(expected, TitleCleaner.Clean(title));
    }

    [Theory]
    [InlineData("First, Second", "First")]
    [InlineData("First; Second", "First")]
    [InlineData("Solo", "Solo")]
    public void PrimaryArtist_keeps_the_first_name(string artist, string expected)
    {
        Assert.Equal(expected, TitleCleaner.PrimaryArtist(artist));
    }

    [Theory]
    [InlineData("Song (feat. A (B))", "Song")]
    [InlineData("Song (Radio - Edit)", "Song")]
    [InlineData("Song [Live (2019) - Tour] - Remastered", "Song")]
    [InlineData("Song feat. Someone", "Song")]
    [InlineData("Song Ft. A & B", "Song")]
    [InlineData("Song feat. Someone - Remix", "Song")]
    [InlineData("A Feat of Strength", "A Feat of Strength")]
    [InlineData("Six ft Under", "Six ft Under")]
    [InlineData("(Intro) - Live", "(Intro) - Live")]
    [InlineData("Song (unclosed", "Song (unclosed")]
    [InlineData("(I Can't Get No) Satisfaction", "Satisfaction")]
    public void Clean_handles_nesting_dashes_and_featured_artists(string title, string expected)
    {
        Assert.Equal(expected, TitleCleaner.Clean(title));
    }
}
