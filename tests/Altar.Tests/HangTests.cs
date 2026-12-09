using System.Diagnostics;
using Altar.Core.Model;
using Altar.Core.Tracking;
using Xunit;

namespace Altar.Tests;

public class HangTests
{
    private static readonly DateTime T0 = new(2026, 11, 29, 12, 0, 0);
    private static readonly IntPtr W = new(0x1234), Other = new(0x5678);

    [Fact]
    public void Hung_only_after_failing_for_the_whole_threshold()
    {
        var d = new HangDetector();
        var five = TimeSpan.FromSeconds(5);
        Assert.False(HangDetector.IsHung(d.Report(W, true, T0), five));
        Assert.False(HangDetector.IsHung(d.Report(W, false, T0.AddSeconds(1)), five));
        Assert.False(HangDetector.IsHung(d.Report(W, false, T0.AddSeconds(5.9)), five));
        Assert.Equal(TimeSpan.FromSeconds(5), d.Report(W, false, T0.AddSeconds(6)));
        Assert.True(HangDetector.IsHung(d.Report(W, false, T0.AddSeconds(6)), five));
    }

    [Fact]
    public void One_answer_clears_it_and_windows_are_independent()
    {
        var d = new HangDetector();
        d.Report(W, false, T0);
        d.Report(Other, false, T0);
        Assert.Null(d.Report(W, true, T0.AddSeconds(10)));
        Assert.Equal(TimeSpan.Zero, d.Report(W, false, T0.AddSeconds(11)));
        Assert.Equal(TimeSpan.FromSeconds(11), d.Report(Other, false, T0.AddSeconds(11)));
    }

    [Fact]
    public void Forget_resets()
    {
        var d = new HangDetector();
        d.Report(W, false, T0);
        d.Forget(W);
        Assert.Equal(TimeSpan.Zero, d.Report(W, false, T0.AddSeconds(30)));
    }

    [Fact]
    public void Default_threshold_is_five_seconds() => Assert.Equal(5, new Settings().HangSeconds);

    [Fact]
    public void Probe_says_a_gone_window_is_responsive() => Assert.True(HangDetector.Probe(new IntPtr(0x7FFFFFF0)));

    private static async Task<(Process p, IntPtr window)> TestWindow(string title, bool frozen)
    {
        var shown = frozen ? "$f.Add_Shown({ $e = [DateTime]::Now.AddSeconds(30); while ([DateTime]::Now -lt $e) { } }); " : "";
        var script = "Add-Type -AssemblyName System.Windows.Forms; " +
                     $"$f = New-Object System.Windows.Forms.Form; $f.Text = '{title}'; " +
                     "$f.StartPosition = 'Manual'; $f.Location = '-3000,-3000'; " + shown +
                     "[System.Windows.Forms.Application]::Run($f)";
        var p = Process.Start(new ProcessStartInfo("powershell.exe", $"-NoProfile -Command \"{script}\"")
            { UseShellExecute = false, CreateNoWindow = true })!;
        for (var i = 0; i < 100; i++)
        {
            var w = Win32SystemView.Instance.Windows(new HashSet<int> { p.Id }).FirstOrDefault(x => x.Title == title);
            if (w != null) return (p, w.Handle);
            await Task.Delay(100);
        }
        p.Kill(true);
        throw new TimeoutException("test window didn't appear");
    }

    [Fact]
    public async Task Probe_tells_a_responsive_window_from_a_frozen_one()
    {
        var (ok, okWin) = await TestWindow("altar-hang-ok", frozen: false);
        var (bad, badWin) = await TestWindow("altar-hang-frozen", frozen: true);
        try
        {
            await Task.Delay(1000);
            Assert.True(HangDetector.Probe(okWin));
            var sw = Stopwatch.StartNew();
            Assert.False(HangDetector.Probe(badWin, timeoutMs: 500));
            Assert.True(sw.ElapsedMilliseconds < 3000);
        }
        finally
        {
            ok.Kill(true); bad.Kill(true);
            ok.Dispose(); bad.Dispose();
        }
    }
}

public class ExitKindTests
{
    [Theory]
    [InlineData(false, 0, ExitKind.Closed)]
    [InlineData(false, 1, ExitKind.Crashed)]
    [InlineData(false, -1, ExitKind.Crashed)]
    [InlineData(false, null, ExitKind.Crashed)]
    [InlineData(true, -1, ExitKind.Closed)]
    [InlineData(true, null, ExitKind.Closed)]
    public void Classify(bool byAltar, int? code, ExitKind expected) =>
        Assert.Equal(expected, ExitKinds.Classify(byAltar, code));

    [Fact]
    public void Describe()
    {
        Assert.Equal("Closed", ExitKinds.Describe(ExitKind.Closed, 0));
        Assert.Equal("Crashed (code 1)", ExitKinds.Describe(ExitKind.Crashed, 1));
        Assert.Equal("Crashed (exit code unknown)", ExitKinds.Describe(ExitKind.Crashed, null));
    }
}
