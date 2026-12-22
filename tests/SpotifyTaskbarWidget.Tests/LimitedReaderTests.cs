using SpotifyTaskbarWidget.Core;

namespace SpotifyTaskbarWidget.Tests;

public class LimitedReaderTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(100, 100)]
    [InlineData(100, 0)]
    [InlineData(100, 7)]
    [InlineData(100, 5000)]
    [InlineData(1000, 1000)]
    public async Task Returns_the_whole_stream_up_to_the_limit(int length, int expectedLength)
    {
        var bytes = new byte[length];
        new Random(1).NextBytes(bytes);

        Assert.Equal(bytes, await LimitedReader.ReadAsync(new MemoryStream(bytes), expectedLength, 1000, default));
    }

    [Theory]
    [InlineData(1001)]
    [InlineData(0)]
    public async Task Gives_nothing_past_the_limit(int expectedLength)
    {
        Assert.Null(await LimitedReader.ReadAsync(new MemoryStream(new byte[1001]), expectedLength, 1000, default));
    }
}
