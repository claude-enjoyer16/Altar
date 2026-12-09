using Altar.Core.Model;
using Altar.Core.Tracking;
using Xunit;

namespace Altar.Tests;

public class QuickLaunchTests
{
    private static FakeSystem PcWithClients()
    {
        var s = new FakeSystem();
        s.Procs.Add(new ProcInfo(10, 1, "RuneLite.exe"));
        s.Procs.Add(new ProcInfo(11, 1, "RuneLite.exe"));
        s.Procs.Add(new ProcInfo(12, 1, "java.exe"));
        s.Procs.Add(new ProcInfo(13, 1, "RuneLite.exe"));
        s.Procs.Add(new ProcInfo(14, 1, "notepad.exe"));
        s.Wins.Add(new WindowInfo(100, 10, "SunAwtFrame", "RuneLite - Tracked"));
        s.Wins.Add(new WindowInfo(110, 11, "SunAwtFrame", "RuneLite - zezima"));
        s.Wins.Add(new WindowInfo(111, 11, "SunAwtDialog", "RuneLite - zezima"));
        s.Wins.Add(new WindowInfo(120, 12, "SunAwtFrame", "RuneLite"));
        s.Wins.Add(new WindowInfo(130, 13, "SunAwtFrame", "RuneLite Launcher"));
        s.Wins.Add(new WindowInfo(140, 14, "SunAwtFrame", "RuneLite - fake"));
        return s;
    }

    [Fact]
    public void Finds_untracked_game_windows_only()
    {
        var found = OtherClients.Find(PcWithClients(), new HashSet<int> { 10 });
        Assert.Equal(new[] { (11, (IntPtr)110, (string?)"zezima"), (12, (IntPtr)120, null) },
            found.Select(c => (c.Pid, c.Window, c.Name)));
    }

    [Fact]
    public void Nothing_when_everything_is_tracked_or_absent()
    {
        Assert.Empty(OtherClients.Find(new FakeSystem(), new HashSet<int>()));
        Assert.Empty(OtherClients.Find(PcWithClients(), new HashSet<int> { 10, 11, 12 }));
    }

    [Theory]
    [InlineData("RuneLite - zezima", "zezima")]
    [InlineData("RuneLite - Tea Harbor", "Tea Harbor")]
    [InlineData("RuneLite", null)]
    [InlineData("RuneLite - ", null)]
    public void Name_from_title(string title, string? name) => Assert.Equal(name, OtherClient.NameFromTitle(title));

    [Fact]
    public void Hotbar_is_one_hidden_launcher_that_allows_an_account_twice()
    {
        var data = new AltarData();
        data.Launchers.Add(new Launcher { Name = "Bossing" });
        var bar = data.Hotbar;
        Assert.Same(bar, data.Hotbar);
        Assert.True(bar.IsHotbar);
        Assert.Equal(new[] { "Bossing" }, data.UserLaunchers.Select(l => l.Name));

        var account = Guid.NewGuid();
        bar.AddEntry(account, Guid.NewGuid());
        bar.AddEntry(account, Guid.NewGuid());
        Assert.Equal(2, bar.Entries.Count);
        var normal = data.Launchers[0];
        normal.AddEntry(account, Guid.NewGuid());
        Assert.Throws<InvalidOperationException>(() => normal.AddEntry(account, Guid.NewGuid()));

        Assert.Equal(2, data.LaunchersUsingAccount(account).Count);
        data.DeleteAccount(account);
        Assert.All(bar.Entries, e => Assert.True(e.IsGhost));
    }

    [Fact]
    public void Hotbar_is_saved()
    {
        var dir = Directory.CreateTempSubdirectory("altar-hotbar-");
        try
        {
            var data = new AltarData();
            data.Hotbar.AddEntry(Guid.NewGuid(), Guid.NewGuid()).Scale = 1.5;
            var store = new Altar.Core.Storage.DataStore(Path.Combine(dir.FullName, "altar.json"), new Altar.Core.Storage.DpapiSecretProtector());
            store.Save(data);
            var loaded = store.Load();
            Assert.Empty(loaded.UserLaunchers);
            Assert.Equal(1.5, loaded.Hotbar.Entries.Single().Scale);
            Assert.Single(loaded.Launchers);
        }
        finally { dir.Delete(true); }
    }
}
