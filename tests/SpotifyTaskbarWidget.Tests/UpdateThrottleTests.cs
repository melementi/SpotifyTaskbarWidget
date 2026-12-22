using SpotifyTaskbarWidget.Core;

namespace SpotifyTaskbarWidget.Tests;

public class UpdateThrottleTests
{
    [Fact]
    public void RunsAtOnceAfterAQuietPeriod() =>
        Assert.Equal(1000, UpdateThrottle.Reschedule(null, 0, 1000, 33));

    [Fact]
    public void WaitsForTheIntervalAfterTheLastUpdate() =>
        Assert.Equal(1033, UpdateThrottle.Reschedule(null, 1000, 1005, 33));

    [Fact]
    public void KeepsAnUpdateThatIsDueSooner() =>
        Assert.Null(UpdateThrottle.Reschedule(1033, 1000, 1005, 100));

    [Fact]
    public void BringsForwardAnUpdateThatIsDueLater() =>
        Assert.Equal(1033, UpdateThrottle.Reschedule(1300, 1000, 1005, 33));

    [Theory]
    [InlineData(33, 32)]
    [InlineData(100, 11)]
    public void LimitsABurstAndStillRunsAfterItsLastEvent(long interval, int most)
    {
        long? due = null;
        long last = 0;
        var updates = 0;
        for (long now = 1000; now < 3000; now++)
        {
            var bursting = now < 2000;
            if (bursting) due = UpdateThrottle.Reschedule(due, last, now, interval) ?? due;
            if (due > now || due is null) continue;
            due = null;
            last = now;
            updates++;
        }

        Assert.InRange(updates, 2, most);
        Assert.InRange(last, 1999, 1999 + interval);
    }
}
