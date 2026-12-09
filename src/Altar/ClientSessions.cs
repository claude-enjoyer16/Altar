using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using Altar.Core.Launching;
using Altar.Core.Model;
using Altar.Core.Tracking;

namespace Altar;

public sealed class ClientSession
{
    public required string AccountName { get; init; }
    public required string ProfileName { get; init; }
    public string? ProxyName { get; init; }
    public required int LauncherPid { get; init; }

    public required Guid LauncherId { get; init; }

    public required LauncherEntry Entry { get; init; }

    public TrackedClient? Client { get; set; }

    public DateTime? ClientStartedUtc { get; set; }
    public string State { get; set; } = "Starting…";
    public bool Exited { get; set; }
    public bool Closing { get; set; }

    public bool ClosedByAltar { get; set; }

    public TimeSpan? UnresponsiveFor { get; set; }

    public bool Hung { get; set; }

    public int? ExitCode { get; set; }

    public bool Crashed => Exited && ExitKinds.Classify(ClosedByAltar, ExitCode) == ExitKind.Crashed;

    public bool CloseWhenFound { get; set; }

    public DateTime IgnoreMovesUntil { get; set; }
}

public sealed class ClientSessions
{
    public static readonly TimeSpan WindowTimeout = TimeSpan.FromSeconds(120);

    private static readonly TimeSpan ReapplyAfter = TimeSpan.FromSeconds(1.5);

    private readonly ClientTracker _tracker = new();
    private readonly SettleTimer _settle = new();
    private MoveWatcher? _watcher;
    private readonly HangDetector _hangs = new();
    private DispatcherTimer? _hangTick;
    private bool _probing;
    private DispatcherTimer? _settleTick;

    public List<ClientSession> All { get; } = new();

    public ClientSession? LatestFor(LauncherEntry entry) => All.LastOrDefault(s => s.Entry == entry);

    public bool IsRunning(LauncherEntry entry) => LatestFor(entry) is { Exited: false };

    public List<ClientSession> RunningFor(Guid launcherId) =>
        All.Where(s => s.LauncherId == launcherId && !s.Exited).ToList();

    public void BringToCenter(ClientSession session)
    {
        if (session.Exited || session.Client is not { } c) return;
        session.IgnoreMovesUntil = DateTime.Now + TimeSpan.FromSeconds(1.5);
        var p = WindowControl.BringToCenter(c.Window);
        AltarLog.Info(p is null
            ? $"Bring to center: window of '{session.AccountName}' is gone"
            : $"Brought '{session.AccountName}' to center at {p.X},{p.Y} {p.Width}x{p.Height}");
    }

    public void ApplyPreset(ClientSession session, WindowPreset preset)
    {
        if (session.Exited || session.Client is not { } c) return;
        var p = WindowControl.OnScreen(preset.PlaceFrom(WindowControl.GetPlacement(c.Window), WindowControl.PrimaryWorkArea()),
            WindowControl.MonitorWorkAreas());
        if (!WindowControl.ApplyPlacement(c.Window, p)) return;
        session.Entry.Placement = p;
        App.Instance.Save();
        AltarLog.Info($"Applied {preset} to '{session.AccountName}': {p.X},{p.Y} {p.Width}x{p.Height}");
        Raise();
    }

    public void ApplyEntryPlacement(LauncherEntry entry)
    {
        if (LatestFor(entry) is { Exited: false, Client: { } c } && entry.Placement is { } p &&
            WindowControl.GetPlacement(c.Window) != p)
            WindowControl.ApplyPlacement(c.Window, p);
    }

    public event Action? Changed;

    public async Task TrackAsync(ClientSession session)
    {
        EnsureWatcher();
        All.Add(session);
        try
        {
            session.State = "Waiting for window…";
            Raise();
            var client = await _tracker.TrackAsync(session.LauncherPid, WindowTimeout);
            session.Client = client;
            session.ClientStartedUtc = RunningClients.ProcessStartUtc(client.ClientPid);
            session.State = "Running";
            AltarLog.Info($"Client for '{session.AccountName}' is pid {client.ClientPid}, window 0x{client.Window.ToInt64():X}");

            PlaceWindow(session, client.Window);
            _watcher!.Watch(client.Window);
            App.Instance.AltDrag.Track(client.Window);
            WatchExit(session, client);
            SaveRunning();
            Raise();
            if (session.CloseWhenFound) { await CloseAsync(session); return; }

            await Task.Delay(ReapplyAfter);
            if (!session.Exited) PlaceWindow(session, client.Window);
        }
        catch (Exception ex)
        {
            session.State = "Lost: " + ex.Message;
            session.Exited = true;
            AltarLog.Error($"Tracking client for '{session.AccountName}' failed: {ex.Message}");
        }
        Raise();
    }

    public void AdoptStillRunning(AltarData data)
    {
        var records = RunningClients.Load(RunningClients.DefaultPath);
        if (records.Count == 0) return;
        EnsureWatcher();
        var adopted = 0;
        foreach (var (rec, window) in RunningClients.StillRunning(records, Win32SystemView.Instance, RunningClients.ProcessStartUtc))
        {
            var launcher = data.Launchers.FirstOrDefault(l => l.Id == rec.LauncherId);
            var entry = launcher?.Entries.FirstOrDefault(e => e.Id == rec.EntryId);
            if (launcher == null || entry == null)
            {
                AltarLog.Info($"Not re-adopting client pid {rec.ClientPid}: its launcher slot no longer exists");
                continue;
            }

            var session = new ClientSession
            {
                AccountName = data.AccountOf(entry)?.DisplayName ?? "(deleted account)",
                ProfileName = data.ProfileOf(entry)?.Name ?? "(deleted profile)",
                ProxyName = data.ProxyOf(entry)?.Name,
                LauncherPid = 0,
                LauncherId = launcher.Id,
                Entry = entry,
                Client = new TrackedClient(0, rec.ClientPid, window),
                ClientStartedUtc = rec.StartedUtc,
                State = "Running",
                IgnoreMovesUntil = DateTime.Now + TimeSpan.FromSeconds(1),
            };
            All.Add(session);
            WindowControl.MakeBorderless(window);
            _watcher!.Watch(window);
            App.Instance.AltDrag.Track(window);
            WatchExit(session, session.Client);
            adopted++;
            AltarLog.Info($"Re-adopted client for '{session.AccountName}' in '{launcher.Name}': pid {rec.ClientPid}, window 0x{window.ToInt64():X}");
        }
        AltarLog.Info($"Re-adopted {adopted} of {records.Count} client(s) from the last run");
        SaveRunning();
        Raise();
    }

    private void SaveRunning()
    {
        try
        {
            RunningClients.Save(RunningClients.DefaultPath, All
                .Where(s => !s.Exited && s.Client != null && s.ClientStartedUtc != null)
                .Select(s => new RunningClient(s.LauncherId, s.Entry.Id, s.Client!.ClientPid, s.ClientStartedUtc!.Value)));
        }
        catch (Exception ex) { AltarLog.Error($"Couldn't write {RunningClients.FileName}: {ex.Message}"); }
    }

    private static void PlaceWindow(ClientSession session, IntPtr hwnd)
    {
        session.IgnoreMovesUntil = DateTime.Now + TimeSpan.FromSeconds(1);
        WindowControl.MakeBorderless(hwnd);
        if (session.Entry.Placement is { } p) WindowControl.Move(hwnd, WindowControl.OnScreen(p, WindowControl.MonitorWorkAreas()));
    }

    private void EnsureWatcher()
    {
        if (_watcher != null) return;
        _watcher = new MoveWatcher();
        _watcher.Moved += OnMoved;
        App.Instance.AltDrag.DragEnded += hwnd =>
            Application.Current?.Dispatcher.BeginInvoke(() => _settle.NotifyEnded(hwnd));
        _settleTick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        _settleTick.Tick += (_, _) => SaveSettled();
        _settleTick.Start();
        _hangTick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _hangTick.Tick += async (_, _) => await CheckHangsAsync();
        _hangTick.Start();
        Application.Current.Exit += (_, _) => _watcher.Dispose();
    }

    private async Task CheckHangsAsync()
    {
        if (_probing) return;
        var live = All.Where(s => !s.Exited && !s.Closing && s.Client != null).ToList();
        if (live.Count == 0) return;
        _probing = true;
        try
        {
            var windows = live.Select(s => s.Client!.Window).ToList();
            var answers = await Task.Run(() => windows.AsParallel().Select(w => (w, ok: HangDetector.Probe(w))).ToList());
            var now = DateTime.Now;
            var threshold = TimeSpan.FromSeconds(Math.Max(1, App.Instance.Data.Settings.HangSeconds));
            var changed = false;
            foreach (var s in live)
            {
                if (s.Exited || s.Closing || s.Client is not { } c) continue;
                var ok = answers.FirstOrDefault(a => a.w == c.Window).ok;
                var forTime = _hangs.Report(c.Window, ok, now);
                var hung = HangDetector.IsHung(forTime, threshold);
                if (hung != s.Hung)
                {
                    AltarLog.Info(hung
                        ? $"Client for '{s.AccountName}' is not responding ({forTime!.Value.TotalSeconds:0} s)"
                        : $"Client for '{s.AccountName}' is responding again");
                    s.Hung = hung;
                    changed = true;
                }
                if (hung || s.UnresponsiveFor != null) changed |= s.UnresponsiveFor?.Seconds != forTime?.Seconds;
                s.UnresponsiveFor = forTime;
            }
            if (changed) Raise();
        }
        finally { _probing = false; }
    }

    private void OnMoved(IntPtr hwnd, bool ended)
    {
        if (!WindowControl.IsBorderless(hwnd)) WindowControl.MakeBorderless(hwnd);
        if (ended) _settle.NotifyEnded(hwnd);
        else _settle.Notify(hwnd, DateTime.Now);
    }

    private void SaveSettled()
    {
        foreach (var hwnd in _settle.TakeSettled(DateTime.Now))
        {
            var session = All.FirstOrDefault(s => !s.Exited && s.Client?.Window == hwnd);
            if (session == null || DateTime.Now < session.IgnoreMovesUntil) continue;
            if (WindowControl.IsMinimizedOrMaximized(hwnd)) continue;
            if (WindowControl.GetPlacement(hwnd) is not { } placement || placement == session.Entry.Placement) continue;

            session.Entry.Placement = placement;
            App.Instance.Save();
            AltarLog.Info($"Saved position for '{session.AccountName}': {placement.X},{placement.Y} {placement.Width}x{placement.Height}");
            Raise();
        }
    }

    private void WatchExit(ClientSession session, TrackedClient client)
    {
        var watcher = ExitWatcher.Open(client.ClientPid);
        if (watcher == null)
        {
            OnExit(session, exitCode: null);
            return;
        }
        watcher.OnExit(code => Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            watcher.Dispose();
            OnExit(session, code);
        }));
    }

    public async Task CloseAsync(ClientSession session)
    {
        if (session.Exited || session.Closing) return;
        session.ClosedByAltar = true;
        if (session.Client is not { } c)
        {
            session.CloseWhenFound = true;
            session.State = "Will close once its window appears…";
            Raise();
            return;
        }
        session.Closing = true;
        session.State = "Closing…";
        Raise();
        await ClientCloser.CloseAsync(c.ClientPid, c.Window, session.AccountName);
        if (!session.Exited && !Win32SystemView.Instance.IsAlive(c.ClientPid)) OnExit(session, null);
    }

    public async Task KillForRelaunchAsync(ClientSession session)
    {
        if (session.Exited || session.Client is not { } c) return;
        session.ClosedByAltar = true;
        session.Closing = true;
        session.State = "Killing to relaunch…";
        Raise();
        await ClientCloser.KillAsync(c.ClientPid, session.AccountName);
        if (!session.Exited && !Win32SystemView.Instance.IsAlive(c.ClientPid)) OnExit(session, null);
    }

    public void Remove(ClientSession session)
    {
        if (!session.Exited) return;
        All.Remove(session);
        Raise();
    }

    private void OnExit(ClientSession session, int? exitCode)
    {
        if (session.Exited) return;
        session.Exited = true;
        session.Closing = false;
        if (session.Client is { } c)
        {
            _watcher?.Unwatch(c.Window);
            App.Instance.AltDrag.Untrack(c.Window);
            _settle.Forget(c.Window);
            _hangs.Forget(c.Window);
        }
        session.Hung = false;
        session.UnresponsiveFor = null;
        SaveRunning();
        session.ExitCode = exitCode;
        var kind = ExitKinds.Classify(session.ClosedByAltar, exitCode);
        session.State = ExitKinds.Describe(kind, exitCode);
        AltarLog.Info($"Client for '{session.AccountName}' {(kind == ExitKind.Closed ? "closed" : "crashed")}" +
                      (session.ClosedByAltar ? " (by Altar)" : "") +
                      (exitCode is { } x ? $", exit code {x}" : ", exit code unknown"));
        Raise();
    }

    private void Raise() => Changed?.Invoke();
}
