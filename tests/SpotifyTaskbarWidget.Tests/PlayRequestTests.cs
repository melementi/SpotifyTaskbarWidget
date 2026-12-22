using SpotifyTaskbarWidget.Core;

namespace SpotifyTaskbarWidget.Tests;

public class PlayRequestTests
{
    [Theory]
    // The exact command wins whenever the player offers it.
    [InlineData(true, false, true, true, PlayAction.Direct)]
    [InlineData(false, true, true, true, PlayAction.Direct)]
    [InlineData(true, null, true, true, PlayAction.Direct)]
    // Only the toggle: safe when the known state is the opposite one.
    [InlineData(true, false, false, true, PlayAction.Toggle)]
    [InlineData(false, true, false, true, PlayAction.Toggle)]
    // A toggle would undo a state that is already right.
    [InlineData(true, true, false, true, PlayAction.None)]
    [InlineData(false, false, false, false, PlayAction.None)]
    // Unknown state or no toggle: the player itself decides about the exact command.
    [InlineData(true, null, false, true, PlayAction.Direct)]
    [InlineData(true, false, false, false, PlayAction.Direct)]
    public void Chooses_the_command(bool play, bool? playing, bool canDirect, bool canToggle, PlayAction expected)
    {
        Assert.Equal(expected, PlayRequest.Choose(play, playing, canDirect, canToggle));
    }
}
