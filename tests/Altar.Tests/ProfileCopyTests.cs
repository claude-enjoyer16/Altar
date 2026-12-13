using System.Text.Json.Nodes;
using Altar.Core.Launching;
using Altar.Core.Model;
using Xunit;

namespace Altar.Tests;

public sealed class ProfileCopyTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("altar-home-").FullName;
    private readonly string _main;
    private readonly RuneLiteHome _home;

    public ProfileCopyTests()
    {
        _main = Path.Combine(_dir, "main", ".runelite");
        Directory.CreateDirectory(Path.Combine(_main, "profiles2"));
        Directory.CreateDirectory(Path.Combine(_main, "repository2"));
        Directory.CreateDirectory(Path.Combine(_main, "logs"));
        Directory.CreateDirectory(Path.Combine(_main, "profiles2-backup1"));
        File.WriteAllText(Path.Combine(_main, "repository2", "client.jar"), "jar");
        File.WriteAllText(Path.Combine(_main, "random.dat"), "rnd");
        File.WriteAllText(Path.Combine(_main, "profiles2", "profiles.json"),
            """{"profiles":[{"id":5,"name":"Corp","sync":false,"active":false,"rev":-1,"defaultForRsProfiles":[]}]}""");
        File.WriteAllText(Path.Combine(_main, "profiles2", "Corp-5.properties"), "runelite.uiEnableCustomChrome=true\nfoo=é\n",
            System.Text.Encoding.Latin1);
        _home = new RuneLiteHome(Path.Combine(_dir, "home"), _main);
    }

    public void Dispose()
    {
        foreach (var d in Directory.Exists(_home.RuneLiteDir) ? Directory.GetDirectories(_home.RuneLiteDir) : Array.Empty<string>())
            if (new DirectoryInfo(d).LinkTarget != null) Directory.Delete(d);
        Directory.Delete(_dir, true);
    }

    private string Source => _home.SourceSettingsFile("Corp");

    [Fact]
    public void EnsureLinks_shares_everything_but_profiles_and_logs()
    {
        _home.EnsureLinks();
        _home.EnsureLinks();

        var repo = new DirectoryInfo(Path.Combine(_home.RuneLiteDir, "repository2"));
        Assert.NotNull(repo.LinkTarget);
        Assert.Equal("jar", File.ReadAllText(Path.Combine(repo.FullName, "client.jar")));
        Assert.Equal("rnd", File.ReadAllText(Path.Combine(_home.RuneLiteDir, "random.dat")));
        Assert.False(Directory.Exists(Path.Combine(_home.RuneLiteDir, "logs")));
        Assert.False(Directory.Exists(Path.Combine(_home.RuneLiteDir, "profiles2-backup1")));
        Assert.Null(new DirectoryInfo(_home.ProfilesDir).LinkTarget);
        Assert.Empty(Directory.GetFiles(_home.ProfilesDir, "*.properties"));
    }

    [Fact]
    public void CreateCopy_adds_a_profile_with_the_sources_settings_and_never_touches_the_source()
    {
        var mainJson = File.ReadAllText(Path.Combine(_main, "profiles2", "profiles.json"));
        var name = _home.CreateCopy(RuneLiteHome.CopyName("Bossing", "alt1"), Source);

        Assert.Equal("Bossing - alt1", name);
        Assert.True(_home.HasCopy(name));
        var file = RuneLiteProfiles.FindSettingsFile(name, out var synced, _home.ProfilesJson)!;
        Assert.False(synced);
        Assert.Equal(File.ReadAllBytes(Source), File.ReadAllBytes(file));
        Assert.Equal(mainJson, File.ReadAllText(Path.Combine(_main, "profiles2", "profiles.json")));

        Assert.Equal("Bossing - alt1 (2)", _home.CreateCopy("Bossing - alt1", Source));
        Assert.Equal(new[] { "Bossing - alt1", "Bossing - alt1 (2)" }, _home.Names());
    }

    [Fact]
    public void Copy_keeps_RuneLites_own_entries_and_fields()
    {
        Directory.CreateDirectory(_home.ProfilesDir);
        File.WriteAllText(_home.ProfilesJson,
            """{"profiles":[{"id":0,"name":"default","sync":true,"active":true,"rev":7,"defaultForRsProfiles":["x"]}],"extra":1}""");
        _home.CreateCopy("A - b", Source);
        var root = JsonNode.Parse(File.ReadAllText(_home.ProfilesJson))!;
        Assert.Equal(1, (int)root["extra"]!);
        var profiles = root["profiles"]!.AsArray();
        Assert.Equal(2, profiles.Count);
        Assert.Equal(7, (int)profiles[0]!["rev"]!);
        Assert.True((long)profiles[1]!["id"]! > 0);
        Assert.Equal(-1, (int)profiles[1]!["rev"]!);
    }

    [Fact]
    public void Reset_and_delete()
    {
        var name = _home.CreateCopy("L - a", Source);
        var file = RuneLiteProfiles.FindSettingsFile(name, out _, _home.ProfilesJson)!;
        RuneLiteProfiles.DisableCustomChrome(name, _home.ProfilesJson);
        Assert.Contains("uiEnableCustomChrome=true", File.ReadAllText(Source));
        File.AppendAllText(file, "changed=1\n");

        _home.ResetCopy(name, Source);
        Assert.Equal(File.ReadAllBytes(Source), File.ReadAllBytes(file));
        Assert.Equal(file, RuneLiteProfiles.FindSettingsFile(name, out _, _home.ProfilesJson));

        _home.DeleteCopy(name);
        Assert.False(_home.HasCopy(name));
        Assert.False(File.Exists(file));
        Assert.Empty(_home.Names());
        _home.DeleteCopy(name);
        Assert.True(File.Exists(Source));
    }

    [Fact]
    public void Missing_source_is_a_clear_error()
    {
        Assert.Throws<FileNotFoundException>(() => _home.SourceSettingsFile("Nope"));
        Assert.Throws<FileNotFoundException>(() => _home.CreateCopy("x", Path.Combine(_dir, "gone.properties")));
    }

    [Fact]
    public void CopyName_is_safe_for_files_and_never_internal()
    {
        Assert.Equal("Bossing - alt1", RuneLiteHome.CopyName(" Bossing ", "alt1"));
        Assert.Equal("a_b - c_d", RuneLiteHome.CopyName("a/b", "c:d"));
        Assert.Equal("x - y", RuneLiteHome.CopyName("$x", "y"));
    }

    [Fact]
    public void Launch_args_point_RuneLite_at_Altars_folder()
    {
        var account = new Account { DisplayName = "alt1", CharacterId = "1", SessionId = "fake-session" };
        var psi = ClientLaunch.BuildStartInfo(@"C:\RL\RuneLite.exe", account, "Bossing - alt1", 10801, @"C:\Users\x\AppData\Local\Altar\RuneLiteHome");
        Assert.Equal(new[]
        {
            "-J", "-DsocksProxyHost=127.0.0.1", "-J", "-DsocksProxyPort=10801",
            "-J", @"-Duser.home=C:\Users\x\AppData\Local\Altar\RuneLiteHome", "--profile=Bossing - alt1",
        }, psi.ArgumentList);
        Assert.DoesNotContain("-Duser.home", string.Join(" ", ClientLaunch.BuildStartInfo(@"C:\RL\RuneLite.exe", account, "p").ArgumentList));
    }

    [Fact]
    public void Copy_slots_ignore_the_profile_list_but_their_source_counts_as_in_use()
    {
        var data = new AltarData();
        var account = new Account { DisplayName = "alt1", CharacterId = "1", SessionId = "fake-session" };
        var raids = new Profile { Name = "Raids" };
        data.Accounts.Add(account);
        data.Profiles.Add(raids);
        var launcher = new Launcher { Name = "Bossing", CopyFromProfileId = raids.Id };
        data.Launchers.Add(launcher);
        var entry = launcher.AddEntry(account.Id, raids.Id);
        entry.ProfileCopy = "Bossing - alt1";

        Assert.Single(data.LaunchersUsingProfile(raids.Id));
        data.DeleteProfile(raids.Id);
        Assert.Null(data.EntryProblem(entry));
        Assert.Null(data.CopySourceOf(launcher));

        entry.ProfileCopy = null;
        Assert.Contains("Profile", data.EntryProblem(entry));
    }

    [Fact]
    public void Copy_settings_are_saved()
    {
        var data = new AltarData();
        var src = Guid.NewGuid();
        var launcher = new Launcher { Name = "L", CopyFromProfileId = src };
        launcher.AddEntry(Guid.NewGuid(), src).ProfileCopy = "L - a";
        data.Launchers.Add(launcher);
        var store = new Altar.Core.Storage.DataStore(Path.Combine(_dir, "altar.json"), new Altar.Core.Storage.DpapiSecretProtector());
        store.Save(data);
        var loaded = store.Load().Launchers.Single();
        Assert.Equal(src, loaded.CopyFromProfileId);
        Assert.Equal("L - a", loaded.Entries.Single().ProfileCopy);
    }
}

public class ScaleTests
{
    [Theory]
    [InlineData("", null)]
    [InlineData("  ", null)]
    [InlineData("1.5", 1.5)]
    [InlineData("1,5", 1.5)]
    [InlineData(" 2 ", 2.0)]
    [InlineData("0.5", 0.5)]
    [InlineData("4", 4.0)]
    [InlineData("1.256", 1.26)]
    public void Valid_scales(string text, double? expected)
    {
        Assert.True(LauncherEntry.TryParseScale(text, out var scale));
        Assert.Equal(expected, scale);
    }

    [Theory]
    [InlineData("0.4")]
    [InlineData("4.1")]
    [InlineData("big")]
    [InlineData("NaN")]
    [InlineData("-1")]
    public void Invalid_scales(string text) => Assert.False(LauncherEntry.TryParseScale(text, out _));

    [Fact]
    public void Scale_goes_to_the_launcher_with_a_dot_whatever_the_culture()
    {
        var account = new Account { DisplayName = "alt1", CharacterId = "1", SessionId = "fake-session" };
        var old = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("fr-FR");
        try
        {
            var psi = ClientLaunch.BuildStartInfo(@"C:\RL\RuneLite.exe", account, "p", null, null, 1.5);
            Assert.Equal(new[] { "--scale=1.5", "--profile=p" }, psi.ArgumentList);
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = old; }
        Assert.DoesNotContain(ClientLaunch.BuildStartInfo(@"C:\RL\RuneLite.exe", account, "p").ArgumentList, a => a.StartsWith("--scale"));
    }

    [Fact]
    public void Java2D_acceleration_off_is_a_launcher_option_only_when_asked()
    {
        var account = new Account { DisplayName = "alt1", CharacterId = "1", SessionId = "fake-session" };
        var off = ClientLaunch.BuildStartInfo(@"C:\RL\RuneLite.exe", account, "p", 10801, null, 2, java2DAccelOff: true).ArgumentList;
        Assert.Equal(new[] { "-J", "-DsocksProxyHost=127.0.0.1", "-J", "-DsocksProxyPort=10801", "--scale=2", "--hw-accel=OFF", "--profile=p" }, off);
        Assert.DoesNotContain(ClientLaunch.BuildStartInfo(@"C:\RL\RuneLite.exe", account, "p").ArgumentList, a => a.StartsWith("--hw-accel"));
    }

    [Fact]
    public void Java2D_acceleration_is_off_by_default_and_saved()
    {
        Assert.True(new Settings().Java2DAccelerationOff);
        var path = Path.Combine(Directory.CreateTempSubdirectory("altar-accel-").FullName, "altar.json");
        var store = new Altar.Core.Storage.DataStore(path, new Altar.Core.Storage.DpapiSecretProtector());
        var data = new AltarData();
        data.Settings.Java2DAccelerationOff = false;
        store.Save(data);
        Assert.False(store.Load().Settings.Java2DAccelerationOff);
    }

    [Fact]
    public void Scale_is_saved()
    {
        var dir = Directory.CreateTempSubdirectory("altar-scale-");
        try
        {
            var data = new AltarData();
            var l = new Launcher { Name = "L" };
            l.AddEntry(Guid.NewGuid(), Guid.NewGuid()).Scale = 1.25;
            data.Launchers.Add(l);
            var store = new Altar.Core.Storage.DataStore(Path.Combine(dir.FullName, "altar.json"), new Altar.Core.Storage.DpapiSecretProtector());
            store.Save(data);
            Assert.Equal(1.25, store.Load().Launchers.Single().Entries.Single().Scale);
        }
        finally { dir.Delete(true); }
    }
}
