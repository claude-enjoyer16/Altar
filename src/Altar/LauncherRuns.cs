using System.Windows;
using Altar.Core.Launching;
using Altar.Core.Model;

namespace Altar;

public sealed class LauncherRuns
{
    private static AltarData Data => App.Instance.Data;
    private static ClientSessions Sessions => App.Instance.Sessions;

    private readonly Dictionary<Guid, CancellationTokenSource> _launching = new();

    private readonly Dictionary<LauncherEntry, string> _notes = new();

    public event Action? Changed;

    public bool IsLaunching(Launcher l) => _launching.ContainsKey(l.Id);

    public bool IsActive(Launcher l) => IsLaunching(l) || Sessions.RunningFor(l.Id).Count > 0;

    public string? NoteFor(LauncherEntry e) => _notes.TryGetValue(e, out var n) ? n : null;

    public void ClearNote(LauncherEntry e)
    {
        if (_notes.Remove(e)) Raise();
    }

    public void Stop(Launcher l)
    {
        if (_launching.TryGetValue(l.Id, out var cts)) cts.Cancel();
    }

    public async Task LaunchAsync(Launcher launcher)
    {
        if (IsLaunching(launcher) || !launcher.CanLaunch) return;

        var cts = new CancellationTokenSource();
        _launching[launcher.Id] = cts;
        var todo = new List<LauncherEntry>();
        foreach (var e in launcher.Entries)
        {
            if (Sessions.IsRunning(e)) { _notes.Remove(e); continue; }
            _notes[e] = "Queued";
            todo.Add(e);
        }
        var already = launcher.Entries.Count - todo.Count;
        AltarLog.Info($"Launching '{launcher.Name}': {todo.Count} slot(s), {Data.Settings.LaunchDelaySeconds} s apart" +
                      (already > 0 ? $" ({already} already running, skipped)" : ""));
        Raise();

        try
        {
            var started = await LaunchSequence.RunAsync(todo, e => LaunchOneAsync(launcher, e),
                TimeSpan.FromSeconds(Math.Max(0, Data.Settings.LaunchDelaySeconds)), cts.Token);
            if (cts.IsCancellationRequested)
            {
                foreach (var e in todo.Where(e => NoteFor(e) == "Queued")) _notes[e] = "Not started (stopped)";
                AltarLog.Info($"Launch of '{launcher.Name}' stopped after {started} client(s)");
            }
            else AltarLog.Info($"Launch of '{launcher.Name}' finished: {started} client(s) started");
        }
        finally
        {
            _launching.Remove(launcher.Id);
            cts.Dispose();
            Raise();
        }
    }

    private readonly HashSet<LauncherEntry> _relaunching = new();

    public bool IsRelaunching(LauncherEntry e) => _relaunching.Contains(e);

    public async Task RelaunchAsync(Launcher launcher, LauncherEntry entry)
    {
        if (!_relaunching.Add(entry)) return;
        try
        {
            AltarLog.Info($"Relaunching '{Data.AccountOf(entry)?.DisplayName ?? "(deleted account)"}' in '{launcher.Name}'");
            _notes[entry] = "Relaunching…";
            Raise();
            if (Sessions.LatestFor(entry) is { Exited: false } live)
            {
                await Sessions.KillForRelaunchAsync(live);
                for (var i = 0; i < 30 && !live.Exited; i++) await Task.Delay(100);
                if (!live.Exited)
                {
                    _notes[entry] = "Failed: the frozen client wouldn't close";
                    return;
                }
            }
            _notes[entry] = "Relaunching…";
            await LaunchOneAsync(launcher, entry);
        }
        finally
        {
            _relaunching.Remove(entry);
            Raise();
        }
    }

    public async Task LaunchSlotAsync(Launcher launcher, LauncherEntry entry)
    {
        if (Sessions.IsRunning(entry) || !_relaunching.Add(entry)) return;
        try
        {
            AltarLog.Info($"Quick launch of '{Data.AccountOf(entry)?.DisplayName ?? "(deleted account)"}' from '{launcher.Name}'");
            _notes[entry] = "Starting…";
            Raise();
            await LaunchOneAsync(launcher, entry);
        }
        finally
        {
            _relaunching.Remove(entry);
            Raise();
        }
    }

    private async Task<bool> LaunchOneAsync(Launcher launcher, LauncherEntry entry)
    {
        var name = Data.AccountOf(entry)?.DisplayName ?? "(deleted account)";
        if (Data.EntryProblem(entry) is { } problem)
            return Block(entry, launcher, name, problem);

        var account = Data.AccountOf(entry)!;
        var proxy = Data.ProxyOf(entry);

        if (proxy != null)
        {
            _notes[entry] = $"Checking relay {proxy.Name}…";
            Raise();
            await App.Instance.CheckRelaysAsync(new[] { proxy });
            var check = App.Instance.RelayStatuses[proxy.Id];
            if (!check.Ok)
                return Block(entry, launcher, name, $"Relay {proxy.Name} failed its check ({check.Error})");
        }

        try
        {
            string profileName;
            Altar.Core.Launching.RuneLiteHome? home = null;
            if (entry.HasOwnCopy)
            {
                ProfileCopies.EnsureExists(launcher, entry);
                profileName = entry.ProfileCopy!;
                home = App.Instance.RuneLiteHome;
            }
            else profileName = Data.ProfileOf(entry)!.Name;

            using var process = ClientLaunch.StartLauncherClient(Data.Settings.RuneLitePath, account, profileName, proxy, home, entry.Scale, Data.Settings.Java2DAccelerationOff);
            _notes.Remove(entry);
            _ = Sessions.TrackAsync(new ClientSession
            {
                AccountName = account.DisplayName,
                ProfileName = profileName,
                ProxyName = proxy?.Name,
                LauncherPid = process.Id,
                LauncherId = launcher.Id,
                Entry = entry,
            });
            Raise();
            return true;
        }
        catch (Exception ex)
        {
            _notes[entry] = "Failed: " + ex.Message;
            AltarLog.Error($"Couldn't launch '{name}' in '{launcher.Name}': {ex.Message}");
            Raise();
            return false;
        }
    }

    private bool Block(LauncherEntry entry, Launcher launcher, string name, string why)
    {
        _notes[entry] = "Blocked: " + why;
        AltarLog.Error($"Blocked '{name}' in '{launcher.Name}': {why}. Not launched.");
        Raise();
        return false;
    }

    public async Task CloseAllAsync(Launcher launcher)
    {
        Stop(launcher);
        var running = Sessions.RunningFor(launcher.Id);
        AltarLog.Info($"Close All on '{launcher.Name}': {running.Count} client(s)");
        await Task.WhenAll(running.Select(s => Sessions.CloseAsync(s)));
    }

    private void Raise() => Changed?.Invoke();
}
