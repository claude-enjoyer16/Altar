using Altar.Core.Model;
using Altar.Core.Storage;

namespace Altar.Tests;

public sealed class StorageTests : IDisposable
{
    private const string FakeSession = "fake-session-1111";
    private const string FakeAccess = "fake-access-2222";
    private const string FakeRefresh = "fake-refresh-3333";

    private readonly string _dir = Path.Combine(Path.GetTempPath(), "altar-tests-" + Guid.NewGuid().ToString("N"));
    private string DataPath => Path.Combine(_dir, DataStore.FileName);

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private DataStore NewStore() => new(DataPath, new DpapiSecretProtector());

    private static AltarData SampleData()
    {
        var data = new AltarData();
        var acc = new Account
        {
            DisplayName = "TestAlt",
            CharacterId = "123456",
            SessionId = FakeSession,
            AccessToken = FakeAccess,
            RefreshToken = FakeRefresh,
        };
        var prof = new Profile { Name = "Bossing" };
        var proxy = new Proxy { Name = "Relay 1", Port = 10801, StartFilePath = @"C:\relays\relay1.bat" };
        data.Accounts.Add(acc);
        data.Profiles.Add(prof);
        data.Proxies.Add(proxy);

        var launcher = new Launcher { Name = "Nex team" };
        launcher.AddEntry(acc.Id, prof.Id, proxy.Id).Placement = new WindowPlacement(10, 20, 800, 600);
        data.Launchers.Add(launcher);
        data.Settings.LaunchDelaySeconds = 7;
        return data;
    }

    [Fact]
    public void Load_WhenNoFile_ReturnsEmptyDataWithDefaults()
    {
        var data = NewStore().Load();
        Assert.Empty(data.Accounts);
        Assert.Equal(10, data.Settings.LaunchDelaySeconds);
        Assert.EndsWith(@"RuneLite\RuneLite.exe", data.Settings.RuneLitePath);
    }

    [Fact]
    public void SaveThenLoad_RoundTripsEverything()
    {
        var original = SampleData();
        NewStore().Save(original);

        var loaded = NewStore().Load();

        var acc = Assert.Single(loaded.Accounts);
        Assert.Equal(original.Accounts[0].Id, acc.Id);
        Assert.Equal("TestAlt", acc.DisplayName);
        Assert.Equal("123456", acc.CharacterId);
        Assert.Equal(FakeSession, acc.SessionId);
        Assert.Equal(FakeAccess, acc.AccessToken);
        Assert.Equal(FakeRefresh, acc.RefreshToken);

        Assert.Equal("Bossing", Assert.Single(loaded.Profiles).Name);
        var proxy = Assert.Single(loaded.Proxies);
        Assert.Equal(10801, proxy.Port);
        Assert.Equal(@"C:\relays\relay1.bat", proxy.StartFilePath);

        var launcher = Assert.Single(loaded.Launchers);
        Assert.Equal("Nex team", launcher.Name);
        var entry = Assert.Single(launcher.Entries);
        Assert.Equal(acc.Id, entry.AccountId);
        Assert.Equal(proxy.Id, entry.ProxyId);
        Assert.Equal(new WindowPlacement(10, 20, 800, 600), entry.Placement);
        Assert.Equal(7, loaded.Settings.LaunchDelaySeconds);
    }

    [Fact]
    public void Save_NeverWritesSecretsInPlainText()
    {
        NewStore().Save(SampleData());
        var text = File.ReadAllText(DataPath);

        Assert.DoesNotContain(FakeSession, text);
        Assert.DoesNotContain(FakeAccess, text);
        Assert.DoesNotContain(FakeRefresh, text);
        Assert.Contains("TestAlt", text);
    }

    [Fact]
    public void Save_LeavesNoTempFileBehind()
    {
        NewStore().Save(SampleData());
        Assert.False(File.Exists(DataPath + ".tmp"));
    }

    [Fact]
    public void Entry_WithoutProxy_RoundTripsAsNull()
    {
        var data = SampleData();
        data.Launchers[0].Entries[0].ProxyId = null;
        data.Launchers[0].Entries[0].Placement = null;
        NewStore().Save(data);

        var entry = NewStore().Load().Launchers[0].Entries[0];
        Assert.Null(entry.ProxyId);
        Assert.Null(entry.Placement);
    }

    [Fact]
    public void Dpapi_EmptyStaysEmpty_AndValuesRoundTrip()
    {
        var p = new DpapiSecretProtector();
        Assert.Equal("", p.Protect(""));
        Assert.Equal("", p.Unprotect(""));
        var enc = p.Protect(FakeAccess);
        Assert.NotEqual(FakeAccess, enc);
        Assert.Equal(FakeAccess, p.Unprotect(enc));
    }
}

public sealed class GhostStorageTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), "altar-ghost-" + Guid.NewGuid().ToString("N") + ".json");
    public void Dispose() { if (File.Exists(_path)) File.Delete(_path); }

    [Fact]
    public void GhostSlot_SurvivesSaveAndLoad()
    {
        var data = new AltarData();
        var launcher = new Launcher { Name = "L" };
        launcher.AddEntry(Guid.NewGuid(), Guid.NewGuid()).AccountId = null;
        data.Launchers.Add(launcher);

        var store = new DataStore(_path, new DpapiSecretProtector());
        store.Save(data);

        Assert.True(store.Load().Launchers[0].Entries[0].IsGhost);
    }
}
