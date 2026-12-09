using System.Diagnostics;
using Altar.Core.Tracking;

namespace Altar.Tests;

internal sealed class FakeSystem : ISystemView
{
    public List<ProcInfo> Procs { get; } = new();
    public List<WindowInfo> Wins { get; } = new();
    public Action<FakeSystem, int>? OnPoll { get; init; }
    private int _poll;

    public IReadOnlyList<ProcInfo> Processes()
    {
        OnPoll?.Invoke(this, _poll++);
        return Procs.ToList();
    }

    public IReadOnlyList<WindowInfo> Windows(IReadOnlySet<int> pids) => Wins.Where(w => pids.Contains(w.Pid)).ToList();
    public bool IsAlive(int pid) => Procs.Any(p => p.Pid == pid);
    public bool IsWindow(IntPtr handle) => Wins.Any(w => w.Handle == handle);

    public void Kill(int pid)
    {
        Procs.RemoveAll(p => p.Pid == pid);
        Wins.RemoveAll(w => w.Pid == pid);
    }
}

public class TrackingTests
{
    private const int Launcher = 100, Client = 200, Unrelated = 300;
    private static readonly TimeSpan Long = TimeSpan.FromSeconds(10);

    private static ClientTracker Tracker(FakeSystem s) => new(s) { PollInterval = TimeSpan.FromMilliseconds(1) };

    private static WindowInfo Splash(int pid, int h) => new(h, pid, "SunAwtFrame", "RuneLite Launcher");
    private static WindowInfo Game(int pid, int h, string title = "RuneLite") => new(h, pid, "SunAwtFrame", title);

    [Fact]
    public async Task FollowsLauncherToChildClient_AndSkipsSplashWindows()
    {
        var s = new FakeSystem
        {
            OnPoll = (s, tick) =>
            {
                switch (tick)
                {
                    case 0:
                        s.Procs.Add(new(Launcher, 1, "RuneLite.exe"));
                        s.Procs.Add(new(Unrelated, 1, "RuneLite.exe"));
                        s.Wins.Add(Game(Unrelated, 999));
                        s.Wins.Add(Splash(Launcher, 1));
                        break;
                    case 2: s.Procs.Add(new(Client, Launcher, "RuneLite.exe")); break;
                    case 3: s.Wins.Add(Splash(Client, 2)); break;
                    case 4: s.Kill(Launcher); break;
                    case 6: s.Wins.Add(Game(Client, 42)); break;
                }
            },
        };

        var c = await Tracker(s).TrackAsync(Launcher, Long);

        Assert.Equal(Client, c.ClientPid);
        Assert.Equal((IntPtr)42, c.Window);
        Assert.Equal(Launcher, c.LauncherPid);
    }

    [Fact]
    public async Task ClientRunningInsideLauncherProcess_IsAlsoFound()
    {
        var s = new FakeSystem
        {
            OnPoll = (s, tick) =>
            {
                if (tick == 0) s.Procs.Add(new(Launcher, 1, "RuneLite.exe"));
                if (tick == 2) s.Wins.Add(Game(Launcher, 7, "RuneLite - SomeAlt"));
            },
        };

        var c = await Tracker(s).TrackAsync(Launcher, Long);
        Assert.Equal(Launcher, c.ClientPid);
    }

    [Fact]
    public async Task GrandchildProcess_IsFollowed()
    {
        var s = new FakeSystem
        {
            OnPoll = (s, tick) =>
            {
                if (tick == 0) { s.Procs.Add(new(Launcher, 1, "RuneLite.exe")); s.Procs.Add(new(150, Launcher, "RuneLite.exe")); }
                if (tick == 1) s.Kill(Launcher);
                if (tick == 2) s.Procs.Add(new(Client, 150, "javaw.exe"));
                if (tick == 3) { s.Kill(150); s.Wins.Add(Game(Client, 8)); }
            },
        };

        Assert.Equal(Client, (await Tracker(s).TrackAsync(Launcher, Long)).ClientPid);
    }

    [Fact]
    public async Task EverythingExitsWithoutAWindow_FailsClearly()
    {
        var s = new FakeSystem
        {
            OnPoll = (s, tick) =>
            {
                if (tick == 0) s.Procs.Add(new(Launcher, 1, "RuneLite.exe"));
                if (tick == 2) s.Kill(Launcher);
            },
        };

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Tracker(s).TrackAsync(Launcher, Long));
        Assert.Contains("exited", ex.Message);
    }

    [Fact]
    public async Task OnlySplashForever_TimesOut()
    {
        var s = new FakeSystem
        {
            OnPoll = (s, tick) =>
            {
                if (tick == 0) { s.Procs.Add(new(Launcher, 1, "RuneLite.exe")); s.Wins.Add(Splash(Launcher, 1)); }
            },
        };

        await Assert.ThrowsAsync<TimeoutException>(() => Tracker(s).TrackAsync(Launcher, TimeSpan.FromMilliseconds(50)));
    }

    [Theory]
    [InlineData("SunAwtFrame", "RuneLite", true)]
    [InlineData("SunAwtFrame", "RuneLite - gayrat89", true)]
    [InlineData("SunAwtFrame", "RuneLite Launcher", false)]
    [InlineData("SunAwtDialog", "RuneLite", false)]
    [InlineData("SunAwtFrame", "Loot Tracker", false)]
    public void IsGameWindow(string cls, string title, bool expected) =>
        Assert.Equal(expected, ClientTracker.IsGameWindow(new WindowInfo(1, 1, cls, title)));
}

public class Win32SystemViewTests
{
    [Fact]
    public void SeesAChildProcessOfARealProcess()
    {
        using var parent = Process.Start(new ProcessStartInfo("cmd.exe", "/c ping -n 4 127.0.0.1 >nul")
            { UseShellExecute = false, CreateNoWindow = true })!;
        try
        {
            ProcInfo? child = null;
            for (var i = 0; i < 40 && child == null; i++)
            {
                child = Win32SystemView.Instance.Processes()
                    .FirstOrDefault(p => p.ParentPid == parent.Id && p.ExeName.Equals("PING.EXE", StringComparison.OrdinalIgnoreCase));
                if (child == null) Thread.Sleep(50);
            }
            Assert.NotNull(child);
            Assert.True(Win32SystemView.Instance.IsAlive(parent.Id));
        }
        finally
        {
            parent.Kill(entireProcessTree: true);
        }
    }

    [Fact]
    public void DeadPid_IsNotAlive()
    {
        using var p = Process.Start(new ProcessStartInfo("cmd.exe", "/c exit 0") { UseShellExecute = false, CreateNoWindow = true })!;
        p.WaitForExit();
        Assert.False(Win32SystemView.Instance.IsAlive(p.Id));
    }
}

public class RealRuneLiteTrackingTests
{
    [Fact]
    public async Task TracksRealRuneLiteToItsGameWindow()
    {
        if (Environment.GetEnvironmentVariable("ALTAR_RUNELITE_IT") != "1") return;

        var exe = Altar.Core.Model.Settings.DefaultRuneLitePath;
        var psi = new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe)! };
        foreach (var n in new[] { "JX_DISPLAY_NAME", "JX_CHARACTER_ID", "JX_SESSION_ID", "JX_ACCESS_TOKEN", "JX_REFRESH_TOKEN" })
            psi.Environment.Remove(n);

        using var launcher = Process.Start(psi)!;
        TrackedClient? c = null;
        try
        {
            c = await new ClientTracker().TrackAsync(launcher.Id, TimeSpan.FromSeconds(90));
            Assert.NotEqual(launcher.Id, c.ClientPid);
            Assert.True(Win32SystemView.Instance.IsWindow(c.Window));
        }
        finally
        {
            try { launcher.Kill(entireProcessTree: true); } catch { }
            if (c != null) try { Process.GetProcessById(c.ClientPid).Kill(); } catch { }
        }
    }
}
