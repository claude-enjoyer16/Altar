namespace Altar.Core.Tracking;

public sealed record TrackedClient(int LauncherPid, int ClientPid, IntPtr Window);

public sealed class ClientTracker
{
    public const string WindowClass = "SunAwtFrame";
    public const string SplashTitle = "RuneLite Launcher";

    private readonly ISystemView _system;

    public TimeSpan PollInterval { get; init; } = TimeSpan.FromMilliseconds(500);

    public ClientTracker(ISystemView? system = null) => _system = system ?? Win32SystemView.Instance;

    public static bool IsGameWindow(WindowInfo w) =>
        w.ClassName == WindowClass &&
        w.Title != SplashTitle &&
        (w.Title == "RuneLite" || w.Title.StartsWith("RuneLite - ", StringComparison.Ordinal));

    public async Task<TrackedClient> TrackAsync(int launcherPid, TimeSpan timeout, CancellationToken ct = default)
    {
        var deadline = DateTime.UtcNow + timeout;
        var known = new HashSet<int> { launcherPid };

        while (true)
        {
            ct.ThrowIfCancellationRequested();

            var processes = _system.Processes();
            var alive = processes.Select(p => p.Pid).ToHashSet();

            bool added;
            do
            {
                added = false;
                foreach (var p in processes)
                    if (p.Pid != p.ParentPid && known.Contains(p.ParentPid) && known.Add(p.Pid))
                        added = true;
            } while (added);

            var living = known.Where(alive.Contains).ToHashSet();
            var window = _system.Windows(living).FirstOrDefault(IsGameWindow);
            if (window != null)
                return new TrackedClient(launcherPid, window.Pid, window.Handle);

            if (living.Count == 0)
                throw new InvalidOperationException("RuneLite exited before its game window appeared.");
            if (DateTime.UtcNow >= deadline)
                throw new TimeoutException($"RuneLite's game window didn't appear within {timeout.TotalSeconds:0} seconds.");

            await Task.Delay(PollInterval, ct);
        }
    }

    public bool IsAlive(TrackedClient c) => _system.IsAlive(c.ClientPid);
    public bool HasWindow(TrackedClient c) => _system.IsWindow(c.Window);
}
