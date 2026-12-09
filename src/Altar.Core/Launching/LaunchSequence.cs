namespace Altar.Core.Launching;

public static class LaunchSequence
{
    public static async Task<int> RunAsync<T>(IReadOnlyList<T> slots, Func<T, Task<bool>> launchOne, TimeSpan stagger,
        CancellationToken stop, Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        delay ??= Task.Delay;
        var started = 0;
        var waitBeforeNext = false;
        foreach (var slot in slots)
        {
            if (stop.IsCancellationRequested) break;
            if (waitBeforeNext && stagger > TimeSpan.Zero)
            {
                try { await delay(stagger, stop); }
                catch (OperationCanceledException) { break; }
                waitBeforeNext = false;
            }
            if (stop.IsCancellationRequested) break;

            var ok = await launchOne(slot);
            if (!ok) continue;
            started++;
            waitBeforeNext = true;
        }
        return started;
    }
}
