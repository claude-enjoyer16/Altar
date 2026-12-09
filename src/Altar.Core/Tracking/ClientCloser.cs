using System.Diagnostics;
using System.Runtime.InteropServices;
using Altar.Core.Launching;

namespace Altar.Core.Tracking;

public static class ClientCloser
{
    public static TimeSpan Grace { get; set; } = TimeSpan.FromSeconds(5);

    public static async Task<bool> CloseAsync(int pid, IntPtr window, string label, CancellationToken ct = default)
    {
        Process process;
        try { process = Process.GetProcessById(pid); }
        catch (ArgumentException) { return false; }

        using (process)
        {
            if (process.HasExited) return false;

            if (window != IntPtr.Zero) PostMessage(window, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(Grace);
            try
            {
                await process.WaitForExitAsync(timeout.Token);
                AltarLog.Info($"Closed client for '{label}'");
                return true;
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
            }

            try
            {
                process.Kill(entireProcessTree: true);
                AltarLog.Info($"Force-killed client for '{label}' (pid {pid}) after {Grace.TotalSeconds:0} s");
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
            }
            return false;
        }
    }

    public static async Task KillAsync(int pid, string label)
    {
        Process process;
        try { process = Process.GetProcessById(pid); }
        catch (ArgumentException) { return; }
        using (process)
        {
            try
            {
                process.Kill(entireProcessTree: true);
                AltarLog.Info($"Force-killed client for '{label}' (pid {pid}) to relaunch it");
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { return; }
            using var timeout = new CancellationTokenSource(Grace);
            try { await process.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException) { AltarLog.Error($"Client for '{label}' (pid {pid}) still running after kill"); }
        }
    }

    private const uint WM_CLOSE = 0x0010;
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
}
