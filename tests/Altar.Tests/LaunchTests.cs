using Altar.Core.Launching;
using Altar.Core.Model;

namespace Altar.Tests;

public sealed class LaunchTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "altar-launch-" + Guid.NewGuid().ToString("N"));

    public LaunchTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private static Account FakeAccount() => new()
    {
        DisplayName = "TestAlt",
        CharacterId = "69420",
        SessionId = "fake-session-abc",
    };

    [Fact]
    public void StartInfo_SetsJxValuesOnTheProcessOnly()
    {
        var psi = ClientLaunch.BuildStartInfo(@"C:\RL\RuneLite.exe", FakeAccount(), "Bossing");

        Assert.False(psi.UseShellExecute);
        Assert.Equal("TestAlt", psi.Environment["JX_DISPLAY_NAME"]);
        Assert.Equal("69420", psi.Environment["JX_CHARACTER_ID"]);
        Assert.Equal("fake-session-abc", psi.Environment["JX_SESSION_ID"]);
        Assert.Null(Environment.GetEnvironmentVariable("JX_SESSION_ID"));
        Assert.Equal(@"C:\RL", psi.WorkingDirectory);
    }

    [Fact]
    public void StartInfo_DropsInheritedJxValues()
    {
        Environment.SetEnvironmentVariable("JX_ACCESS_TOKEN", "fake-inherited");
        try
        {
            var psi = ClientLaunch.BuildStartInfo(@"C:\RL\RuneLite.exe", FakeAccount(), null);
            Assert.False(psi.Environment.ContainsKey("JX_ACCESS_TOKEN"));
        }
        finally
        {
            Environment.SetEnvironmentVariable("JX_ACCESS_TOKEN", null);
        }
    }

    [Fact]
    public void StartInfo_PassesProfileAsOneArgument_EvenWithSpaces()
    {
        var psi = ClientLaunch.BuildStartInfo(@"C:\RL\RuneLite.exe", FakeAccount(), "boss team");
        Assert.Equal(new[] { "--profile=boss team" }, psi.ArgumentList);
    }

    [Fact]
    public void StartInfo_NoProfile_HasNoArguments()
    {
        var psi = ClientLaunch.BuildStartInfo(@"C:\RL\RuneLite.exe", FakeAccount(), "  ");
        Assert.Empty(psi.ArgumentList);
    }

    [Fact]
    public void Start_RefusesAccountMissingRequiredValues()
    {
        var acc = FakeAccount();
        acc.SessionId = "";
        Assert.Throws<InvalidOperationException>(() => ClientLaunch.Start(@"C:\RL\RuneLite.exe", acc, null));
    }

    [Fact]
    public void Start_MissingExe_ThrowsReadableError()
    {
        var ex = Assert.Throws<FileNotFoundException>(() =>
            ClientLaunch.Start(Path.Combine(_dir, "nope.exe"), FakeAccount(), null));
        Assert.Contains("Settings", ex.Message);
    }

    [Fact]
    public void FailedStart_IsLogged_WithoutSecrets()
    {
        var notAnExe = Path.Combine(_dir, "RuneLite.exe");
        File.WriteAllText(notAnExe, "not a program");
        var oldLog = AltarLog.FilePath;
        AltarLog.FilePath = Path.Combine(_dir, "altar.log");
        try
        {
            Assert.ThrowsAny<Exception>(() => ClientLaunch.Start(notAnExe, FakeAccount(), "Bossing"));
            var log = File.ReadAllText(AltarLog.FilePath);
            Assert.Contains("ERROR", log);
            Assert.Contains("TestAlt", log);
            Assert.Contains("Bossing", log);
            Assert.DoesNotContain("fake-session-abc", log);
        }
        finally
        {
            AltarLog.FilePath = oldLog;
        }
    }

    [Fact]
    public void ReadProfileNames_SkipsInternal_Dedupes_Sorts()
    {
        var path = Path.Combine(_dir, "profiles.json");
        File.WriteAllText(path, """
            {"profiles":[
              {"id":-1,"name":"$rsprofile","sync":false,"active":false},
              {"id":2,"name":"pvm","active":true},
              {"id":3,"name":"Bossing"},
              {"id":4,"name":"skilling (1)"},
              {"id":5,"name":"skilling (1)"}
            ]}
            """);

        Assert.Equal(new[] { "Bossing", "pvm", "skilling (1)" }, RuneLiteProfiles.ReadNames(path));
    }

    [Fact]
    public void ReadProfileNames_MissingFile_IsEmpty()
    {
        Assert.Empty(RuneLiteProfiles.ReadNames(Path.Combine(_dir, "missing.json")));
    }
}
