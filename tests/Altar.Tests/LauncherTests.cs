using Altar.Core.Launching;
using Altar.Core.Model;
using Altar.Core.Tracking;
using Xunit;

namespace Altar.Tests;

public class LauncherTests
{
    private static (AltarData data, Launcher launcher, LauncherEntry entry, Profile profile, Proxy proxy) OneSlot()
    {
        var data = new AltarData();
        var account = new Account { DisplayName = "alt1", CharacterId = "1", SessionId = "fake-session" };
        var profile = new Profile { Name = "Corp-1" };
        var proxy = new Proxy { Name = "P1", Port = 10801, StartFilePath = "x.bat" };
        data.Accounts.Add(account);
        data.Profiles.Add(profile);
        data.Proxies.Add(proxy);
        var launcher = new Launcher { Name = "Bossing" };
        data.Launchers.Add(launcher);
        var entry = launcher.AddEntry(account.Id, profile.Id, proxy.Id);
        return (data, launcher, entry, profile, proxy);
    }

    [Fact]
    public void Healthy_entry_has_no_problem()
    {
        var (data, _, entry, _, _) = OneSlot();
        Assert.Null(data.EntryProblem(entry));
    }

    [Fact]
    public void Deleting_profile_in_use_blocks_only_that_slot()
    {
        var (data, launcher, entry, profile, _) = OneSlot();
        Assert.Single(data.LaunchersUsingProfile(profile.Id));
        data.DeleteProfile(profile.Id);
        Assert.Empty(data.Profiles);
        Assert.Equal(profile.Id, entry.ProfileId);
        Assert.Contains("Profile", data.EntryProblem(entry));
        Assert.True(launcher.CanLaunch);
    }

    [Fact]
    public void Deleting_proxy_in_use_never_turns_into_no_proxy()
    {
        var (data, _, entry, _, proxy) = OneSlot();
        Assert.Single(data.LaunchersUsingProxy(proxy.Id));
        data.DeleteProxy(proxy.Id);
        Assert.Equal(proxy.Id, entry.ProxyId);
        Assert.Contains("Proxy", data.EntryProblem(entry));

        entry.ProxyId = null;
        Assert.Null(data.EntryProblem(entry));
    }

    [Fact]
    public void Ghost_and_incomplete_accounts_are_problems()
    {
        var (data, _, entry, _, _) = OneSlot();
        data.Accounts[0].SessionId = "";
        Assert.Contains("JX_", data.EntryProblem(entry));
        data.DeleteAccount(data.Accounts[0].Id);
        Assert.Contains("deleted", data.EntryProblem(entry));
    }

    [Fact]
    public void MoveEntry_reorders_and_ignores_the_ends()
    {
        var l = new Launcher();
        var a = l.AddEntry(Guid.NewGuid(), Guid.NewGuid());
        var b = l.AddEntry(Guid.NewGuid(), Guid.NewGuid());
        var c = l.AddEntry(Guid.NewGuid(), Guid.NewGuid());
        l.MoveEntry(c, -1);
        Assert.Equal(new[] { a, c, b }, l.Entries);
        l.MoveEntry(a, -1);
        l.MoveEntry(b, +1);
        Assert.Equal(new[] { a, c, b }, l.Entries);
    }

    [Fact]
    public void MoveAccount_reorders_and_the_order_is_saved()
    {
        var data = new AltarData();
        foreach (var n in new[] { "a", "b", "c" }) data.Accounts.Add(new Account { DisplayName = n, CharacterId = "1", SessionId = "fake" });
        Assert.True(data.MoveAccount(data.Accounts[2], -1));
        Assert.False(data.MoveAccount(data.Accounts[0], -1));
        Assert.False(data.MoveAccount(data.Accounts[2], +1));
        Assert.Equal("a,c,b", string.Join(",", data.Accounts.Select(x => x.DisplayName)));

        var dir = Directory.CreateTempSubdirectory("altar-order-");
        try
        {
            var store = new Altar.Core.Storage.DataStore(Path.Combine(dir.FullName, "altar.json"), new Altar.Core.Storage.DpapiSecretProtector());
            store.Save(data);
            Assert.Equal("a,c,b", string.Join(",", store.Load().Accounts.Select(x => x.DisplayName)));
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void CenterPlacement_keeps_visible_size_and_fixes_bad_ones()
    {
        var work = new WindowPlacement(0, 0, 1920, 1040);
        Assert.Equal(new WindowPlacement(450, 170, 1020, 700), WindowControl.CenterPlacement(work, 1020, 700));
        Assert.Equal(new WindowPlacement(560, 220, 800, 600), WindowControl.CenterPlacement(work, 10, 10));
        var big = WindowControl.CenterPlacement(work, 5000, 3000);
        Assert.Equal((1728, 936), (big.Width, big.Height));
        var shifted = WindowControl.CenterPlacement(new WindowPlacement(100, 50, 1820, 1030), 800, 600);
        Assert.Equal((610, 265), (shifted.X, shifted.Y));
    }
}

public class LaunchSequenceTests
{
    private sealed class Recorder
    {
        public readonly List<string> Events = new();
        public Task Delay(TimeSpan t, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            Events.Add($"wait {t.TotalSeconds}");
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task Waits_between_started_clients_only()
    {
        var r = new Recorder();
        var started = await LaunchSequence.RunAsync(new[] { "a", "b", "c" }, s =>
        {
            r.Events.Add(s);
            return Task.FromResult(s != "b");
        }, TimeSpan.FromSeconds(10), CancellationToken.None, r.Delay);

        Assert.Equal(2, started);
        Assert.Equal(new[] { "a", "wait 10", "b", "c" }, r.Events);
    }

    [Fact]
    public async Task Stop_cancels_remaining_slots()
    {
        var r = new Recorder();
        using var cts = new CancellationTokenSource();
        var started = await LaunchSequence.RunAsync(new[] { "a", "b", "c" }, s =>
        {
            r.Events.Add(s);
            if (s == "a") cts.Cancel();
            return Task.FromResult(true);
        }, TimeSpan.FromSeconds(10), cts.Token, r.Delay);

        Assert.Equal(1, started);
        Assert.Equal(new[] { "a" }, r.Events);
    }

    [Fact]
    public async Task Real_delay_can_be_stopped_midway()
    {
        using var cts = new CancellationTokenSource();
        var run = LaunchSequence.RunAsync(new[] { 1, 2 }, _ => Task.FromResult(true), TimeSpan.FromSeconds(30), cts.Token);
        await Task.Delay(100);
        cts.Cancel();
        Assert.Equal(1, await run.WaitAsync(TimeSpan.FromSeconds(5)));
    }
}

public class AltarWindowTests
{
    private static readonly WindowPlacement[] TwoScreens =
    {
        new(0, 0, 1920, 1040),
        new(1920, 0, 2560, 1400),
    };

    [Theory]
    [InlineData(100, 100, 1000, 600, true)]
    [InlineData(2500, 300, 1000, 600, true)]
    [InlineData(1700, 100, 1000, 600, true)]
    [InlineData(-950, 100, 1000, 600, false)]
    [InlineData(-850, 100, 1000, 600, true)]
    [InlineData(5000, 100, 1000, 600, false)]
    [InlineData(100, 1030, 1000, 600, false)]
    [InlineData(100, -20, 1000, 600, false)]
    [InlineData(100, 100, 0, 0, false)]
    public void Saved_position_is_used_only_if_its_title_bar_is_reachable(int x, int y, int w, int h, bool ok) =>
        Assert.Equal(ok, WindowControl.IsGrabbable(new WindowPlacement(x, y, w, h), TwoScreens));

    [Fact]
    public void Saved_position_is_stored()
    {
        var dir = Directory.CreateTempSubdirectory("altar-win-");
        try
        {
            var data = new AltarData();
            data.Settings.AltarWindow = new WindowPlacement(10, 20, 1000, 600);
            data.Settings.AltarWindowMaximized = true;
            var store = new Altar.Core.Storage.DataStore(Path.Combine(dir.FullName, "altar.json"), new Altar.Core.Storage.DpapiSecretProtector());
            store.Save(data);
            var loaded = store.Load().Settings;
            Assert.Equal(new WindowPlacement(10, 20, 1000, 600), loaded.AltarWindow);
            Assert.True(loaded.AltarWindowMaximized);
        }
        finally { dir.Delete(true); }
    }
}
