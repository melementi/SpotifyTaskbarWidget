namespace SpotifyTaskbarWidget.Core;

public enum PlayAction
{
    None,
    Direct,
    Toggle,
}

public static class PlayRequest
{
    // playing is null while the player is loading or closing; a toggle could then do the opposite of what was asked.
    public static PlayAction Choose(bool play, bool? playing, bool canDirect, bool canToggle)
    {
        if (canDirect) return PlayAction.Direct;
        if (playing == play) return PlayAction.None;
        return canToggle && playing is not null ? PlayAction.Toggle : PlayAction.Direct;
    }
}
