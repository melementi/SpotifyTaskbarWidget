using SpotifyTaskbarWidget.Core;

namespace SpotifyTaskbarWidget.Tests;

public class TaskbarLayoutTests
{
    private static readonly ScreenRect Monitor = new(0, 0, 1920, 1080);
    private static readonly ScreenRect Below = new(0, 1080, 1920, 2160);
    private static readonly ScreenRect Bar = new(0, 1032, 1920, 1080);

    [Fact]
    public void UsesTheConfiguredWidthWhenThereIsRoom() =>
        Assert.Equal(new ScreenRect(12, 1032, 702, 1080), TaskbarLayout.Place(Bar, 800, 1, 690));

    [Fact]
    public void StopsShortOfTheStartButton() =>
        Assert.Equal(new ScreenRect(12, 1032, 488, 1080), TaskbarLayout.Place(Bar, 500, 1, 690));

    [Fact]
    public void UsesTheConfiguredWidthWhenTheStartButtonIsUnknown() =>
        Assert.Equal(690, TaskbarLayout.Place(Bar, null, 1, 690)?.Width);

    [Fact]
    public void ScalesMarginAndWidth() =>
        Assert.Equal(new ScreenRect(18, 1032, 1053, 1080), TaskbarLayout.Place(Bar, 1200, 1.5, 690));

    [Theory]
    [InlineData(224, 1, true)]
    [InlineData(223, 1, false)]
    [InlineData(336, 1.5, true)]
    [InlineData(335, 1.5, false)]
    [InlineData(0, 1, false)]
    public void NeedsRoomForTheMinimumWidth(int startLeft, double scale, bool fits) =>
        Assert.Equal(fits, TaskbarLayout.Place(Bar, startLeft, scale, 690) is not null);

    [Theory]
    [InlineData(0, true)]
    [InlineData(24, true)]
    [InlineData(25, false)]
    [InlineData(46, false)]
    [InlineData(48, false)]
    public void CountsTheBarAsShownFromHalfwayUp(int slidDown, bool shown)
    {
        var bar = Bar with { Top = Bar.Top + slidDown, Bottom = Bar.Bottom + slidDown };
        Assert.Equal(shown, TaskbarLayout.MostlyOn(bar, Monitor));
    }

    [Fact]
    public void AnEmptyBarIsNotShown() =>
        Assert.False(TaskbarLayout.MostlyOn(new ScreenRect(0, 0, 0, 0), Monitor));

    [Fact]
    public void AHiddenBarStillTouchesItsOwnMonitorWithAnotherOneBelow()
    {
        var hidden = Bar with { Top = 1078, Bottom = 1126 };
        Assert.True(TaskbarLayout.MostlyOn(hidden, Below));
        Assert.True(TaskbarLayout.Touches(hidden, Monitor));
        Assert.True(TaskbarLayout.Touches(hidden with { Top = 1080, Bottom = 1128 }, Monitor));
    }

    [Fact]
    public void ABarOnAnotherMonitorDoesNotTouch() =>
        Assert.False(TaskbarLayout.Touches(new ScreenRect(0, 2112, 1920, 2160), Monitor));

    [Theory]
    [InlineData(0, 0, 1920, 1080, true)]
    [InlineData(-8, -8, 1928, 1088, true)]
    [InlineData(-8, -8, 1928, 1040, false)]
    [InlineData(1, 0, 1920, 1080, false)]
    [InlineData(0, 1080, 1920, 2160, false)]
    public void CoversOnlyWhenNothingOfTheMonitorIsLeft(int left, int top, int right, int bottom, bool covers) =>
        Assert.Equal(covers, TaskbarLayout.Covers(new ScreenRect(left, top, right, bottom), Monitor));
}
