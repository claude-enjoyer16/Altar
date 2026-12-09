using System.Runtime.InteropServices;
using Altar.Core.Model;
using Altar.Core.Tracking;

namespace Altar.Tests;

public class BorderStyleTests
{
    [Theory]
    [InlineData(0x16CA0000L, 0x100L)]
    [InlineData(0x16CF0000L, 0x100L)]
    public void RealRuneLiteStyles_StripToVisibleClipChildrenOnly(long style, long ex)
    {
        var (s, e) = WindowControl.StripBorders(style, ex);
        Assert.Equal(0x16000000L, s);
        Assert.Equal(0L, e);
        Assert.False(WindowControl.HasBorders(s, e));
    }

    [Fact]
    public void AlreadyBorderless_HasNoBorders() => Assert.False(WindowControl.HasBorders(0x16000000L, 0));
}

public class SettleTimerTests
{
    private static readonly IntPtr A = 1, B = 2;
    private static readonly DateTime T0 = new(2026, 1, 1, 12, 0, 0);

    [Fact]
    public void ManyEventsDuringADrag_SettleOnceAfterQuietPeriod()
    {
        var t = new SettleTimer { Quiet = TimeSpan.FromMilliseconds(600) };
        for (var i = 0; i < 10; i++) t.Notify(A, T0.AddMilliseconds(i * 50));

        Assert.Empty(t.TakeSettled(T0.AddMilliseconds(800)));
        Assert.Equal(new[] { A }, t.TakeSettled(T0.AddMilliseconds(1100)));
        Assert.Empty(t.TakeSettled(T0.AddMilliseconds(5000)));
    }

    [Fact]
    public void MoveSizeEnd_SettlesImmediately()
    {
        var t = new SettleTimer();
        t.Notify(A, T0);
        t.NotifyEnded(A);
        Assert.Equal(new[] { A }, t.TakeSettled(T0));
    }

    [Fact]
    public void WindowsSettleIndependently()
    {
        var t = new SettleTimer { Quiet = TimeSpan.FromMilliseconds(600) };
        t.Notify(A, T0);
        t.Notify(B, T0.AddMilliseconds(500));
        Assert.Equal(new[] { A }, t.TakeSettled(T0.AddMilliseconds(700)));
        Assert.Equal(new[] { B }, t.TakeSettled(T0.AddMilliseconds(1200)));
    }

    [Fact]
    public void ForgottenWindow_NeverSettles()
    {
        var t = new SettleTimer();
        t.Notify(A, T0);
        t.Forget(A);
        Assert.Empty(t.TakeSettled(T0.AddSeconds(10)));
    }
}

public sealed class WindowControlTests : IDisposable
{
    private const uint WS_OVERLAPPEDWINDOW = 0x00CF0000;
    private readonly IntPtr _hwnd = CreateWindowExW(0x100, "STATIC", "altar-test", WS_OVERLAPPEDWINDOW,
        100, 100, 400, 300, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);

    public void Dispose() => DestroyWindow(_hwnd);

    [Fact]
    public void MakeBorderless_RemovesBorders_AndKeepsOuterRect()
    {
        Assert.NotEqual(IntPtr.Zero, _hwnd);
        var before = WindowControl.GetPlacement(_hwnd);
        Assert.False(WindowControl.IsBorderless(_hwnd));

        WindowControl.MakeBorderless(_hwnd);

        Assert.True(WindowControl.IsBorderless(_hwnd));
        Assert.Equal(before, WindowControl.GetPlacement(_hwnd));
    }

    [Fact]
    public void Move_SetsExactOuterPositionAndSize()
    {
        WindowControl.MakeBorderless(_hwnd);
        var target = new WindowPlacement(-1900, 40, 765, 503);
        WindowControl.Move(_hwnd, target);
        Assert.Equal(target, WindowControl.GetPlacement(_hwnd));
    }

    [Fact]
    public void GoneWindow_HasNoPlacement()
    {
        Assert.Null(WindowControl.GetPlacement(new IntPtr(0x7FFF0001)));
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateWindowExW(uint ex, string cls, string name, uint style, int x, int y, int w, int h,
        IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);

    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr h);
}
