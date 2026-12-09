using System.Diagnostics;
using System.Text.Json;
using Altar.Core.Launching;

namespace Altar.Core.Tracking;

public sealed record RunningClient(Guid LauncherId, Guid EntryId, int ClientPid, DateTime StartedUtc);

public static class RunningClients
{
    public const string FileName = "running.json";
    public static string DefaultPath => Path.Combine(AppContext.BaseDirectory, FileName);

    private static readonly TimeSpan SameStart = TimeSpan.FromSeconds(1);

    public static void Save(string path, IEnumerable<RunningClient> clients)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(clients.ToList(), new JsonSerializerOptions { WriteIndented = true }));
        File.Move(tmp, path, overwrite: true);
    }

    public static List<RunningClient> Load(string path)
    {
        try
        {
            return File.Exists(path)
                ? JsonSerializer.Deserialize<List<RunningClient>>(File.ReadAllText(path)) ?? new()
                : new();
        }
        catch (Exception ex)
        {
            AltarLog.Error($"Couldn't read {FileName}, ignoring it: {ex.Message}");
            return new();
        }
    }

    public static List<(RunningClient Record, IntPtr Window)> StillRunning(
        IEnumerable<RunningClient> records, ISystemView system, Func<int, DateTime?> startedUtc)
    {
        var result = new List<(RunningClient, IntPtr)>();
        foreach (var r in records)
        {
            if (!system.IsAlive(r.ClientPid)) continue;
            if (startedUtc(r.ClientPid) is not { } started || (started - r.StartedUtc).Duration() > SameStart) continue;
            var window = system.Windows(new HashSet<int> { r.ClientPid }).FirstOrDefault(ClientTracker.IsGameWindow);
            if (window != null) result.Add((r, window.Handle));
        }
        return result;
    }

    public static DateTime? ProcessStartUtc(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            return p.StartTime.ToUniversalTime();
        }
        catch { return null; }
    }
}
