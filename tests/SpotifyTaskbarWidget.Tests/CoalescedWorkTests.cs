using SpotifyTaskbarWidget.Core;

namespace SpotifyTaskbarWidget.Tests;

public class CoalescedWorkTests
{
    private static readonly DateTimeOffset T0 = new(2026, 9, 30, 12, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task A_burst_during_a_run_gives_exactly_one_more_run_with_the_first_waiting_time()
    {
        var runs = new List<DateTimeOffset>();
        var started = new SemaphoreSlim(0);
        var release = new SemaphoreSlim(0);
        var work = new CoalescedWork(async at =>
        {
            lock (runs) runs.Add(at);
            started.Release();
            await release.WaitAsync();
        });

        work.Request(T0);
        Assert.True(await started.WaitAsync(Limit));
        for (var i = 1; i <= 5; i++) work.Request(T0.AddSeconds(i));
        release.Release();
        Assert.True(await started.WaitAsync(Limit));
        release.Release();

        Assert.False(await started.WaitAsync(TimeSpan.FromMilliseconds(100)));
        Assert.Equal([T0, T0.AddSeconds(1)], runs);
    }

    [Fact]
    public async Task A_failed_run_does_not_stop_later_ones()
    {
        var attempts = 0;
        var succeeded = new TaskCompletionSource();
        var failed = new TaskCompletionSource();
        var work = new CoalescedWork(_ =>
        {
            if (Interlocked.Increment(ref attempts) == 1)
            {
                failed.SetResult();
                throw new InvalidOperationException();
            }
            succeeded.SetResult();
            return Task.CompletedTask;
        });

        work.Request(T0);
        await failed.Task.WaitAsync(Limit);
        work.Request(T0);

        await succeeded.Task.WaitAsync(Limit);
    }

    [Fact]
    public async Task The_last_of_many_concurrent_requests_is_never_lost()
    {
        var latest = 0;
        var seen = 0;
        var work = new CoalescedWork(_ =>
        {
            Volatile.Write(ref seen, Volatile.Read(ref latest));
            return Task.CompletedTask;
        });

        Parallel.For(0, 10_000, _ =>
        {
            Interlocked.Increment(ref latest);
            work.Request(T0);
        });

        Assert.True(await Task.Run(() => SpinWait.SpinUntil(() => Volatile.Read(ref seen) == 10_000, Limit)));
    }
}
