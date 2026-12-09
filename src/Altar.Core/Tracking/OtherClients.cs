namespace Altar.Core.Tracking;

public sealed record OtherClient(int Pid, IntPtr Window, string? Name)
{
    public static string? NameFromTitle(string title) =>
        title.StartsWith("RuneLite - ", StringComparison.Ordinal) ? title["RuneLite - ".Length..].Trim() is { Length: > 0 } n ? n : null : null;
}

public static class OtherClients
{
    private static readonly HashSet<string> ClientExes = new(StringComparer.OrdinalIgnoreCase)
        { "RuneLite.exe", "java.exe", "javaw.exe" };

    public static IReadOnlyList<OtherClient> Find(ISystemView system, IReadOnlySet<int> trackedPids)
    {
        var pids = system.Processes()
            .Where(p => ClientExes.Contains(p.ExeName) && !trackedPids.Contains(p.Pid))
            .Select(p => p.Pid).ToHashSet();
        if (pids.Count == 0) return Array.Empty<OtherClient>();
        return system.Windows(pids)
            .Where(ClientTracker.IsGameWindow)
            .Select(w => new OtherClient(w.Pid, w.Handle, OtherClient.NameFromTitle(w.Title)))
            .OrderBy(c => c.Name == null).ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ThenBy(c => c.Pid)
            .ToList();
    }
}
