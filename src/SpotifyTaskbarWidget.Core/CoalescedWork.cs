namespace SpotifyTaskbarWidget.Core;

// Runs work on the thread pool, one run at a time. Requests made during a run are answered together by one
// more run, so a burst of events costs at most two and the last one is never lost.
// The work gets the time of the first request it answers.
public sealed class CoalescedWork(Func<DateTimeOffset, Task> work)
{
    private readonly object gate = new();
    private DateTimeOffset? waiting;
    private bool running;

    public void Request(DateTimeOffset at)
    {
        lock (gate)
        {
            waiting ??= at;
            if (running) return;
            running = true;
        }
        _ = Task.Run(RunAsync);
    }

    private async Task RunAsync()
    {
        while (true)
        {
            DateTimeOffset at;
            lock (gate)
            {
                if (waiting is not { } next)
                {
                    running = false;
                    return;
                }
                waiting = null;
                at = next;
            }

            try
            {
                await work(at);
            }
            catch (Exception)
            {
                // The work handles what it expects; anything else must not end the runs that follow.
            }
        }
    }
}
