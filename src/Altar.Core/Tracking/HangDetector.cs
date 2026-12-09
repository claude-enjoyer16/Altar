using System.Runtime.InteropServices;

namespace Altar.Core.Tracking;

public sealed class HangDetector
{
    private readonly Dictionary<IntPtr, DateTime> _unresponsiveSince = new();

    public TimeSpan? Report(IntPtr window, bool responsive, DateTime now)
    {
        if (responsive)
        {
            _unresponsiveSince.Remove(window);
            return null;
        }
        if (!_unresponsiveSince.TryGetValue(window, out var since)) _unresponsiveSince[window] = since = now;
        return now - since;
    }

    public static bool IsHung(TimeSpan? unresponsiveFor, TimeSpan threshold) =>
        unresponsiveFor is { } t && t >= threshold;

    public void Forget(IntPtr window) => _unresponsiveSince.Remove(window);

    public static bool Probe(IntPtr window, int timeoutMs = 500)
    {
        if (!IsWindow(window)) return true;
        return SendMessageTimeout(window, WM_NULL, IntPtr.Zero, IntPtr.Zero, SMTO_ABORTIFHUNG | SMTO_BLOCK,
            (uint)timeoutMs, out _) != IntPtr.Zero;
    }

    private const uint WM_NULL = 0, SMTO_BLOCK = 0x1, SMTO_ABORTIFHUNG = 0x2;
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);
}
