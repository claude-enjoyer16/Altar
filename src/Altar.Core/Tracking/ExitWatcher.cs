using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Altar.Core.Tracking;

public sealed class ExitWatcher : IDisposable
{
    private readonly SafeProcessHandle _handle;
    private readonly ManualResetEvent _event;
    private RegisteredWaitHandle? _registration;

    private ExitWatcher(SafeProcessHandle handle)
    {
        _handle = handle;
        _event = new ManualResetEvent(false) { SafeWaitHandle = new SafeWaitHandle(handle.DangerousGetHandle(), ownsHandle: false) };
    }

    public static ExitWatcher? Open(int pid)
    {
        var h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION | SYNCHRONIZE, false, pid);
        return h.IsInvalid ? null : new ExitWatcher(h);
    }

    public void OnExit(Action<int?> onExit)
    {
        _registration = ThreadPool.RegisterWaitForSingleObject(_event, (_, _) =>
        {
            int? code = GetExitCodeProcess(_handle, out var c) ? (int)c : null;
            onExit(code);
        }, null, Timeout.Infinite, executeOnlyOnce: true);
    }

    public Task<int?> WaitAsync()
    {
        var tcs = new TaskCompletionSource<int?>(TaskCreationOptions.RunContinuationsAsynchronously);
        OnExit(code => tcs.TrySetResult(code));
        return tcs.Task;
    }

    public void Dispose()
    {
        _registration?.Unregister(null);
        _event.Dispose();
        _handle.Dispose();
    }

    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000, SYNCHRONIZE = 0x100000;
    [DllImport("kernel32.dll", SetLastError = true)] private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll")] private static extern bool GetExitCodeProcess(SafeProcessHandle h, out uint code);
}
