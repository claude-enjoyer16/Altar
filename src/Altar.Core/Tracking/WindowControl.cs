using System.Runtime.InteropServices;
using Altar.Core.Model;

namespace Altar.Core.Tracking;

public static class WindowControl
{
    private const long WS_CAPTION = 0x00C00000, WS_THICKFRAME = 0x00040000, WS_SYSMENU = 0x00080000,
        WS_MINIMIZEBOX = 0x00020000, WS_MAXIMIZEBOX = 0x00010000;
    private const long WS_EX_DLGMODALFRAME = 0x1, WS_EX_WINDOWEDGE = 0x100, WS_EX_CLIENTEDGE = 0x200,
        WS_EX_STATICEDGE = 0x20000;

    public const long BorderStyles = WS_CAPTION | WS_THICKFRAME | WS_SYSMENU | WS_MINIMIZEBOX | WS_MAXIMIZEBOX;
    public const long BorderExStyles = WS_EX_DLGMODALFRAME | WS_EX_WINDOWEDGE | WS_EX_CLIENTEDGE | WS_EX_STATICEDGE;

    public static (long Style, long ExStyle) StripBorders(long style, long exStyle) =>
        (style & ~BorderStyles, exStyle & ~BorderExStyles);

    public static bool HasBorders(long style, long exStyle) =>
        (style & BorderStyles) != 0 || (exStyle & BorderExStyles) != 0;

    public static void MakeBorderless(IntPtr hwnd)
    {
        var style = GetWindowLongPtr(hwnd, GWL_STYLE).ToInt64();
        var ex = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
        if (!HasBorders(style, ex)) return;
        var (s, e) = StripBorders(style, ex);
        SetWindowLongPtr(hwnd, GWL_STYLE, new IntPtr(s));
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(e));
        SetWindowPos(hwnd, IntPtr.Zero, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
    }

    public static bool IsBorderless(IntPtr hwnd) =>
        !HasBorders(GetWindowLongPtr(hwnd, GWL_STYLE).ToInt64(), GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64());

    public static WindowPlacement? GetPlacement(IntPtr hwnd) =>
        GetWindowRect(hwnd, out var r) ? new WindowPlacement(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top) : null;

    public static bool IsMinimizedOrMaximized(IntPtr hwnd) => IsIconic(hwnd) || IsZoomed(hwnd);

    public static void Move(IntPtr hwnd, WindowPlacement p) =>
        SetWindowPos(hwnd, IntPtr.Zero, p.X, p.Y, p.Width, p.Height, SWP_NOZORDER | SWP_NOACTIVATE);

    public const int CenterMinWidth = 800, CenterMinHeight = 600;

    public static WindowPlacement CenterPlacement(WindowPlacement workArea, int width, int height)
    {
        int maxW = workArea.Width * 9 / 10, maxH = workArea.Height * 9 / 10;
        var w = Math.Min(Math.Max(width, CenterMinWidth), maxW);
        var h = Math.Min(Math.Max(height, CenterMinHeight), maxH);
        return new WindowPlacement(workArea.X + (workArea.Width - w) / 2, workArea.Y + (workArea.Height - h) / 2, w, h);
    }

    public static WindowPlacement PrimaryWorkArea()
    {
        SystemParametersInfo(SPI_GETWORKAREA, 0, out var r, 0);
        return new WindowPlacement(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top);
    }

    public static WindowPlacement? BringToCenter(IntPtr hwnd)
    {
        if (!IsWindow(hwnd)) return null;
        if (IsIconic(hwnd) || IsZoomed(hwnd)) ShowWindow(hwnd, SW_RESTORE);
        var current = GetPlacement(hwnd) ?? new WindowPlacement(0, 0, 0, 0);
        var target = CenterPlacement(PrimaryWorkArea(), current.Width, current.Height);
        SetWindowPos(hwnd, HWND_TOP, target.X, target.Y, target.Width, target.Height, SWP_SHOWWINDOW);
        SetForegroundWindow(hwnd);
        return target;
    }

    public static bool IsGrabbable(WindowPlacement p, IEnumerable<WindowPlacement> screens, int titleHeight = 34, int minVisible = 100)
    {
        if (p.Width <= 0 || p.Height <= 0) return false;
        foreach (var s in screens)
        {
            var left = Math.Max(p.X, s.X);
            var right = Math.Min(p.X + p.Width, s.X + s.Width);
            var top = Math.Max(p.Y, s.Y);
            var bottom = Math.Min(p.Y + titleHeight, s.Y + s.Height);
            if (right - left >= minVisible && bottom - top >= titleHeight / 2) return true;
        }
        return false;
    }

    public static List<WindowPlacement> MonitorWorkAreas()
    {
        var list = new List<(bool Primary, WindowPlacement Area)>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (h, _, _, _) =>
        {
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (GetMonitorInfo(h, ref mi))
                list.Add(((mi.dwFlags & 1) != 0, new WindowPlacement(mi.rcWork.Left, mi.rcWork.Top,
                    mi.rcWork.Right - mi.rcWork.Left, mi.rcWork.Bottom - mi.rcWork.Top)));
            return true;
        }, IntPtr.Zero);
        return list.OrderByDescending(m => m.Primary).Select(m => m.Area).ToList();
    }

    public static WindowPlacement OnScreen(WindowPlacement p, IReadOnlyList<WindowPlacement> monitors)
    {
        if (monitors.Count == 0 || IsGrabbable(p, monitors)) return p;
        var main = monitors[0];
        return new WindowPlacement(main.X + (main.Width - p.Width) / 2, main.Y + Math.Max(0, (main.Height - p.Height) / 2), p.Width, p.Height);
    }

    public static bool ApplyPlacement(IntPtr hwnd, WindowPlacement p)
    {
        if (!IsWindow(hwnd)) return false;
        if (IsIconic(hwnd) || IsZoomed(hwnd)) ShowWindow(hwnd, SW_RESTORE);
        Move(hwnd, p);
        return true;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
    private delegate bool MonitorEnumProc(IntPtr monitor, IntPtr hdc, IntPtr rect, IntPtr data);
    [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc proc, IntPtr data);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFO info);

    public static bool BringToFront(IntPtr hwnd)
    {
        if (!IsWindow(hwnd)) return false;
        if (IsIconic(hwnd)) ShowWindow(hwnd, SW_RESTORE);
        SetForegroundWindow(hwnd);
        return true;
    }

    public static bool RequestClose(IntPtr hwnd) => IsWindow(hwnd) && PostMessage(hwnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);

    private const uint WM_CLOSE = 0x0010;
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);

    private const int SW_RESTORE = 9;
    private const uint SPI_GETWORKAREA = 0x30, SWP_SHOWWINDOW = 0x40;
    private static readonly IntPtr HWND_TOP = IntPtr.Zero;
    [DllImport("user32.dll")] private static extern bool SystemParametersInfo(uint action, uint param, out RECT r, uint winIni);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr h);
    private const int GWL_STYLE = -16, GWL_EXSTYLE = -20;
    private const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10, SWP_FRAMECHANGED = 0x20;

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] private static extern IntPtr GetWindowLongPtr(IntPtr h, int index);
    [DllImport("user32.dll")] private static extern IntPtr SetWindowLongPtr(IntPtr h, int index, IntPtr value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr h);
}
