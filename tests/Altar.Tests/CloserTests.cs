using System.Diagnostics;
using Altar.Core.Tracking;

namespace Altar.Tests;

public class CloserTests
{
    public CloserTests() => ClientCloser.Grace = TimeSpan.FromSeconds(2);

    [Fact]
    public async Task ProcessWithoutWindow_IsForceKilledAfterGrace()
    {
        using var p = Process.Start(new ProcessStartInfo("ping.exe", "-n 60 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true })!;
        var sw = Stopwatch.StartNew();

        var polite = await ClientCloser.CloseAsync(p.Id, IntPtr.Zero, "test");

        Assert.False(polite);
        Assert.True(p.WaitForExit(3000));
        Assert.True(sw.Elapsed >= TimeSpan.FromSeconds(1.9), "should wait the grace period first");
    }

    [Fact]
    public async Task AlreadyExited_IsFine()
    {
        using var p = Process.Start(new ProcessStartInfo("cmd.exe", "/c exit 0") { UseShellExecute = false, CreateNoWindow = true })!;
        p.WaitForExit();
        Assert.False(await ClientCloser.CloseAsync(p.Id, IntPtr.Zero, "test"));
    }

    [Fact]
    public async Task WindowThatHonoursClose_ClosesPolitely()
    {
        const string script = "Add-Type -AssemblyName System.Windows.Forms; " +
                              "$f = New-Object System.Windows.Forms.Form; $f.Text = 'altar-close-test'; " +
                              "$f.StartPosition = 'Manual'; $f.Location = '-3000,-3000'; " +
                              "[System.Windows.Forms.Application]::Run($f)";
        using var p = Process.Start(new ProcessStartInfo("powershell.exe", $"-NoProfile -Command \"{script}\"")
            { UseShellExecute = false, CreateNoWindow = true })!;
        try
        {
            WindowInfo? w = null;
            for (var i = 0; i < 100 && w == null; i++)
            {
                w = Win32SystemView.Instance.Windows(new HashSet<int> { p.Id }).FirstOrDefault(x => x.Title == "altar-close-test");
                if (w == null) await Task.Delay(100);
            }
            Assert.NotNull(w);

            Assert.True(await ClientCloser.CloseAsync(p.Id, w!.Handle, "test"));
            Assert.True(p.HasExited);
        }
        finally
        {
            if (!p.HasExited) p.Kill(true);
        }
    }
}

public class ExitWatcherTests
{
    [Fact]
    public async Task ReportsExitCode_OfAProcessAltarDidNotStartItself()
    {
        int pid;
        using (var p = Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 2 127.0.0.1 >nul & exit 3")
                   { UseShellExecute = false, CreateNoWindow = true })!)
            pid = p.Id;

        using var w = ExitWatcher.Open(pid);
        Assert.NotNull(w);
        var code = await w!.WaitAsync().WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(3, code);
    }

    [Fact]
    public async Task AlreadyExited_IsNullOrReportsAtOnce()
    {
        int pid;
        using (var p = Process.Start(new ProcessStartInfo("cmd.exe", "/c exit 0") { UseShellExecute = false, CreateNoWindow = true })!)
        {
            pid = p.Id;
            p.WaitForExit();
        }
        using var w = ExitWatcher.Open(pid);
        if (w != null) Assert.Equal(0, await w.WaitAsync().WaitAsync(TimeSpan.FromSeconds(2)));
    }
}
