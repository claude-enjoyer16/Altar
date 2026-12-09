using System.Runtime.InteropServices;

namespace Altar.Core.Tracking;

public sealed class SettleTimer
{
    private readonly Dictionary<IntPtr, DateTime> _lastEvent = new();

    public TimeSpan Quiet { get; init; } = TimeSpan.FromMilliseconds(600);

    public void Notify(IntPtr hwnd, DateTime now) => _lastEvent[hwnd] = now;

    public void NotifyEnded(IntPtr hwnd) => _lastEvent[hwnd] = DateTime.MinValue;

    public List<IntPtr> TakeSettled(DateTime now)
    {
        var settled = _lastEvent.Where(kv => now - kv.Value >= Quiet).Select(kv => kv.Key).ToList();
        foreach (var h in settled) _lastEvent.Remove(h);
        return settled;
    }

    public void Forget(IntPtr hwnd) => _lastEvent.Remove(hwnd);
}

public sealed class MoveWatcher : IDisposable
{
    private const uint EVENT_SYSTEM_MOVESIZEEND = 0x000B;
    private const uint EVENT_OBJECT_LOCATIONCHANGE = 0x800B;
    private const uint WINEVENT_OUTOFCONTEXT = 0x0;
    private const int OBJID_WINDOW = 0;

    private readonly HashSet<IntPtr> _watched = new();
    private readonly WinEventProc _proc;
    private readonly IntPtr _hookMoveSizeEnd, _hookLocation;

    public event Action<IntPtr, bool>? Moved;

    public MoveWatcher()
    {
        _proc = OnEvent;
        _hookMoveSizeEnd = SetWinEventHook(EVENT_SYSTEM_MOVESIZEEND, EVENT_SYSTEM_MOVESIZEEND, IntPtr.Zero, _proc, 0, 0, WINEVENT_OUTOFCONTEXT);
        _hookLocation = SetWinEventHook(EVENT_OBJECT_LOCATIONCHANGE, EVENT_OBJECT_LOCATIONCHANGE, IntPtr.Zero, _proc, 0, 0, WINEVENT_OUTOFCONTEXT);
    }

    public void Watch(IntPtr hwnd) => _watched.Add(hwnd);
    public void Unwatch(IntPtr hwnd) => _watched.Remove(hwnd);

    private void OnEvent(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (idObject != OBJID_WINDOW || idChild != 0 || !_watched.Contains(hwnd)) return;
        Moved?.Invoke(hwnd, evt == EVENT_SYSTEM_MOVESIZEEND);
    }

    public void Dispose()
    {
        if (_hookMoveSizeEnd != IntPtr.Zero) UnhookWinEvent(_hookMoveSizeEnd);
        if (_hookLocation != IntPtr.Zero) UnhookWinEvent(_hookLocation);
    }

    private delegate void WinEventProc(IntPtr hook, uint evt, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc proc, uint pid, uint thread, uint flags);

    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
}
