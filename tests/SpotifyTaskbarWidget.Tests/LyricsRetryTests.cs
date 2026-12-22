using SpotifyTaskbarWidget.Core;

namespace SpotifyTaskbarWidget.Tests;

public class LyricsRetryTests
{
    [Theory]
    [InlineData(0, null, 5)]
    [InlineData(1, null, 15)]
    [InlineData(2, null, 30)]
    [InlineData(3, null, 60)]
    [InlineData(0, 2, 5)]
    [InlineData(0, 120, 120)]
    [InlineData(3, 61, 61)]
    [InlineData(0, -5, 5)]
    [InlineData(0, 86400, 600)]
    public void Delay_follows_the_schedule_and_the_server(int attempt, int? retryAfter, int expected)
    {
        var header = retryAfter is { } seconds ? TimeSpan.FromSeconds(seconds) : (TimeSpan?)null;

        Assert.Equal(TimeSpan.FromSeconds(expected), LyricsRetry.DelayFor(attempt, header));
    }

    [Theory]
    [InlineData(4)]
    [InlineData(-1)]
    public void Gives_up_after_the_schedule(int attempt)
    {
        Assert.Null(LyricsRetry.DelayFor(attempt, TimeSpan.FromSeconds(1)));
    }
}
