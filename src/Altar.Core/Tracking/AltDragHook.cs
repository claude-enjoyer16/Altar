using System.Runtime.InteropServices;
using Altar.Core.Launching;

namespace Altar.Core.Tracking;

public sealed class AltDragHook : IDisposable
{
    public const int SnapThreshold = 20;

    private readonly object _gate = new();
    private readonly HashSet<IntPtr> _clients = new();
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _started = new();
    private uint _threadId;
    private IntPtr _hook;
    private HookProc? _proc;

    private IntPtr _dragWindow;
    private int _dragButtonUp;
    private bool _resizing;
    private Edges _edges;
    private POINT _startCursor;
    private Rect _startRect;
    private List<Rect> _snapTargets = new();
    private bool _draggedThisAltPress;

    private Rect _latest;
    private Rect? _lastSent;
    private long _lastSentAt;
    private int _eventCount;

    public const int MoveRate = 2, ResizeRate = 5;

    private static readonly long PendingTimeout = System.Diagnostics.Stopwatch.Frequency / 20;

    public volatile bool Enabled;

    public volatile bool LiveResize;

    public const int OutlineThickness = 3;
    private const int OutlineColor = 0xF26558;
    private readonly IntPtr[] _bars = new IntPtr[4];
    private WndProc? _barProc;
    private bool _outlineShown;

    public event Action<IntPtr>? DragEnded;

    public AltDragHook(bool enabled)
    {
        Enabled = enabled;
        _thread = new Thread(Run) { IsBackground = true, Name = "Altar Alt+drag", Priority = ThreadPriority.Highest };
        _thread.Start();
        _started.Wait(TimeSpan.FromSeconds(5));
    }

    public void Track(IntPtr hwnd) { lock (_gate) _clients.Add(hwnd); }
    public void Untrack(IntPtr hwnd) { lock (_gate) _clients.Remove(hwnd); }
    private bool IsClient(IntPtr hwnd) { lock (_gate) return _clients.Contains(hwnd); }

    private void Run()
    {
        _threadId = GetCurrentThreadId();
        _proc = OnMouse;
        _hook = SetWindowsHookEx(WH_MOUSE_LL, _proc, GetModuleHandle(null), 0);
        if (_hook == IntPtr.Zero) AltarLog.Error($"Alt+drag: couldn't install mouse hook (error {Marshal.GetLastWin32Error()})");
        try { CreateOutline(); }
        catch (Exception ex) { AltarLog.Error($"Alt+drag: couldn't create resize outline ({ex.Message})"); }
        _started.Set();
        while (GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0) { TranslateMessage(ref msg); DispatchMessage(ref msg); }
        if (_hook != IntPtr.Zero) UnhookWindowsHookEx(_hook);
    }

    private IntPtr OnMouse(int code, IntPtr wParam, IntPtr lParam)
    {
        if (code < 0) return CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
        try
        {
            var msg = (int)wParam;
            var info = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);

            if (_dragWindow != IntPtr.Zero)
            {
                if (msg == WM_MOUSEMOVE) { DragTo(info.pt); return CallNextHookEx(IntPtr.Zero, code, wParam, lParam); }
                if (msg == _dragButtonUp) { EndDrag(); return (IntPtr)1; }
                if (IsButton(msg)) return (IntPtr)1;
                return CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
            }

            if (!Alt()) _draggedThisAltPress = false;

            if (Enabled && msg is WM_LBUTTONDOWN or WM_MBUTTONDOWN or WM_RBUTTONDOWN && Alt() && Ctrl())
            {
                var root = GetAncestor(WindowFromPoint(info.pt), GA_ROOT);
                if (root != IntPtr.Zero && IsClient(root) && !IsIconic(root) && !IsZoomed(root) && GetWindowRect(root, out var wr))
                {
                    StartDrag(root, msg, info.pt, new Rect(wr.Left, wr.Top, wr.Right, wr.Bottom));
                    return (IntPtr)1;
                }
            }
        }
        catch (Exception ex)
        {
            AltarLog.Error($"Alt+drag: {ex.Message}");
            _dragWindow = IntPtr.Zero;
            HideOutline();
        }
        return CallNextHookEx(IntPtr.Zero, code, wParam, lParam);
    }

    private bool UseOutline => !LiveResize && _bars[0] != IntPtr.Zero;

    private void CreateOutline()
    {
        _barProc = DefWindowProc;
        var wc = new WNDCLASSEX
        {
            cbSize = Marshal.SizeOf<WNDCLASSEX>(),
            lpfnWndProc = _barProc,
            hInstance = GetModuleHandle(null),
            hbrBackground = CreateSolidBrush(OutlineColor),
            lpszClassName = "Altar.ResizeOutline",
        };
        if (RegisterClassEx(ref wc) == 0) throw new InvalidOperationException($"RegisterClassEx error {Marshal.GetLastWin32Error()}");
        for (var i = 0; i < _bars.Length; i++)
        {
            var h = CreateWindowEx(WS_EX_TOOLWINDOW | WS_EX_TOPMOST | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT | WS_EX_LAYERED,
                wc.lpszClassName, "", WS_POPUP, 0, 0, 1, 1, IntPtr.Zero, IntPtr.Zero, wc.hInstance, IntPtr.Zero);
            if (h == IntPtr.Zero) throw new InvalidOperationException($"CreateWindowEx error {Marshal.GetLastWin32Error()}");
            SetLayeredWindowAttributes(h, 0, 255, LWA_ALPHA);
            _bars[i] = h;
        }
    }

    private void ShowOutline(Rect r)
    {
        int t = OutlineThickness, w = r.Width, h = r.Height;
        Place(_bars[0], r.Left, r.Top, w, t);
        Place(_bars[1], r.Left, r.Bottom - t, w, t);
        Place(_bars[2], r.Left, r.Top, t, h);
        Place(_bars[3], r.Right - t, r.Top, t, h);
        _outlineShown = true;

        static void Place(IntPtr bar, int x, int y, int cx, int cy) =>
            SetWindowPos(bar, HWND_TOPMOST, x, y, Math.Max(cx, 1), Math.Max(cy, 1), SWP_NOACTIVATE | SWP_SHOWWINDOW);
    }

    private void HideOutline()
    {
        if (!_outlineShown) return;
        foreach (var bar in _bars) if (bar != IntPtr.Zero) ShowWindow(bar, SW_HIDE);
        _outlineShown = false;
    }

    private void StartDrag(IntPtr hwnd, int downMsg, POINT pt, Rect rect)
    {
        _dragWindow = hwnd;
        _dragButtonUp = downMsg + 1;
        _resizing = downMsg != WM_LBUTTONDOWN;
        _edges = _resizing ? AltDragMath.ResizeEdgesAt(rect, pt.X, pt.Y) : Edges.None;
        _startCursor = pt;
        _startRect = rect;
        _snapTargets = SnapTargets(hwnd);
        _latest = rect;
        _lastSent = null;
        _eventCount = 0;
    }

    private void DragTo(POINT pt)
    {
        int dx = pt.X - _startCursor.X, dy = pt.Y - _startCursor.Y;
        var shift = (GetAsyncKeyState(VK_SHIFT) & 0x8000) != 0;
        var r = _resizing ? AltDragMath.Resize(_startRect, _edges, dx, dy) : AltDragMath.Move(_startRect, dx, dy);
        if (shift)
            r = _resizing ? AltDragMath.SnapResize(r, _edges, _snapTargets, SnapThreshold)
                          : AltDragMath.SnapMove(r, _snapTargets, SnapThreshold);
        _latest = r;

        if (_resizing && UseOutline) { ShowOutline(r); return; }

        if (++_eventCount % (_resizing ? ResizeRate : MoveRate) != 0) return;
        if (_lastSent is { } sent && !IsAt(_dragWindow, sent) &&
            System.Diagnostics.Stopwatch.GetTimestamp() - _lastSentAt < PendingTimeout) return;
        Send(r);
    }

    private void Send(Rect r)
    {
        _lastSent = r;
        _lastSentAt = System.Diagnostics.Stopwatch.GetTimestamp();
        SetWindowPos(_dragWindow, IntPtr.Zero, r.Left, r.Top, r.Width, r.Height,
            SWP_NOZORDER | SWP_NOACTIVATE | SWP_ASYNCWINDOWPOS | (_resizing ? 0 : SWP_NOSIZE));
    }

    private static bool IsAt(IntPtr hwnd, Rect r) =>
        GetWindowRect(hwnd, out var w) && w.Left == r.Left && w.Top == r.Top && w.Right == r.Right && w.Bottom == r.Bottom;

    private void EndDrag()
    {
        HideOutline();
        if (_lastSent != _latest && !(_lastSent is null && _latest == _startRect)) Send(_latest);
        var window = _dragWindow;
        _dragWindow = IntPtr.Zero;
        try { DragEnded?.Invoke(window); } catch {  }
        _snapTargets = new();
        if (Alt() && !_draggedThisAltPress)
        {
            keybd_event(0xFF, 0, 0, UIntPtr.Zero);
            keybd_event(0xFF, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        }
        _draggedThisAltPress = true;
    }

    private static bool Ctrl() => ((GetAsyncKeyState(VK_LCONTROL) | GetAsyncKeyState(VK_RCONTROL)) & 0x8000) != 0;

    private static bool Alt() => ((GetAsyncKeyState(VK_LMENU) | GetAsyncKeyState(VK_RMENU)) & 0x8000) != 0;

    private static bool IsButton(int msg) => msg is WM_LBUTTONDOWN or WM_LBUTTONUP or WM_MBUTTONDOWN or WM_MBUTTONUP
        or WM_RBUTTONDOWN or WM_RBUTTONUP;

    private static List<Rect> SnapTargets(IntPtr except)
    {
        var list = new List<Rect>();
        EnumWindows((h, _) =>
        {
            if (h == except || !IsWindowVisible(h) || IsIconic(h)) return true;
            if (DwmGetWindowAttribute(h, DWMWA_CLOAKED, out int cloaked, 4) == 0 && cloaked != 0) return true;
            RECT r;
            if (DwmGetWindowAttribute(h, DWMWA_EXTENDED_FRAME_BOUNDS, out r, Marshal.SizeOf<RECT>()) != 0 && !GetWindowRect(h, out r)) return true;
            if (r.Right - r.Left > 0 && r.Bottom - r.Top > 0) list.Add(new Rect(r.Left, r.Top, r.Right, r.Bottom));
            return true;
        }, IntPtr.Zero);
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (m, _, _, _) =>
        {
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (GetMonitorInfo(m, ref mi))
            {
                list.Add(new Rect(mi.rcWork.Left, mi.rcWork.Top, mi.rcWork.Right, mi.rcWork.Bottom));
                list.Add(new Rect(mi.rcMonitor.Left, mi.rcMonitor.Top, mi.rcMonitor.Right, mi.rcMonitor.Bottom));
            }
            return true;
        }, IntPtr.Zero);
        return list;
    }

    public void Dispose()
    {
        if (_threadId != 0) PostThreadMessage(_threadId, WM_QUIT, IntPtr.Zero, IntPtr.Zero);
    }

    private const int WH_MOUSE_LL = 14;
    private const int WM_MOUSEMOVE = 0x200, WM_LBUTTONDOWN = 0x201, WM_LBUTTONUP = 0x202, WM_RBUTTONDOWN = 0x204,
        WM_RBUTTONUP = 0x205, WM_MBUTTONDOWN = 0x207, WM_MBUTTONUP = 0x208, WM_QUIT = 0x12;
    private const int VK_SHIFT = 0x10, VK_LMENU = 0xA4, VK_RMENU = 0xA5, VK_LCONTROL = 0xA2, VK_RCONTROL = 0xA3;
    private const uint GA_ROOT = 2, KEYEVENTF_KEYUP = 2;
    private const uint SWP_NOSIZE = 0x1, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10, SWP_ASYNCWINDOWPOS = 0x4000;
    private const uint SWP_SHOWWINDOW = 0x40, WS_POPUP = 0x80000000, LWA_ALPHA = 2;
    private const uint WS_EX_TOOLWINDOW = 0x80, WS_EX_TOPMOST = 0x8, WS_EX_NOACTIVATE = 0x08000000, WS_EX_TRANSPARENT = 0x20, WS_EX_LAYERED = 0x80000;
    private const int SW_HIDE = 0;
    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9, DWMWA_CLOAKED = 14;

    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MSLLHOOKSTRUCT { public POINT pt; public uint mouseData, flags, time; public IntPtr extra; }
    [StructLayout(LayoutKind.Sequential)] private struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public POINT pt; }
    [StructLayout(LayoutKind.Sequential)] private struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WNDCLASSEX
    {
        public int cbSize; public uint style; public WndProc lpfnWndProc; public int cbClsExtra, cbWndExtra;
        public IntPtr hInstance, hIcon, hCursor, hbrBackground; public string? lpszMenuName; public string lpszClassName; public IntPtr hIconSm;
    }

    private delegate IntPtr WndProc(IntPtr h, uint msg, IntPtr w, IntPtr l);
    private delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);
    private delegate bool EnumWindowsProc(IntPtr h, IntPtr l);
    private delegate bool MonitorEnumProc(IntPtr m, IntPtr hdc, IntPtr rect, IntPtr data);

    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetWindowsHookEx(int id, HookProc proc, IntPtr mod, uint thread);
    [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr h);
    [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? name);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll")] private static extern int GetMessage(out MSG m, IntPtr h, uint min, uint max);
    [DllImport("user32.dll")] private static extern bool TranslateMessage(ref MSG m);
    [DllImport("user32.dll")] private static extern IntPtr DispatchMessage(ref MSG m);
    [DllImport("user32.dll")] private static extern bool PostThreadMessage(uint thread, int msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(POINT p);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr h, uint flags);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr h);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc f, IntPtr l);
    [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc f, IntPtr data);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO mi);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT value, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern ushort RegisterClassEx(ref WNDCLASSEX wc);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern IntPtr CreateWindowEx(uint exStyle, string cls, string name, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr DefWindowProc(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateSolidBrush(int color);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int value, int size);
}
