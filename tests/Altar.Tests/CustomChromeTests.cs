using System.Text;
using Altar.Core.Launching;

namespace Altar.Tests;

public sealed class CustomChromeTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "altar-chrome-" + Guid.NewGuid().ToString("N"));
    private string Json => Path.Combine(_dir, "profiles.json");

    public CustomChromeTests()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Json, """
            {"profiles":[
              {"id":-1,"name":"$rsprofile","sync":true},
              {"id":111,"name":"raids-1","sync":false},
              {"id":222,"name":"skilling","sync":false},
              {"id":333,"name":"synced one","sync":true},
              {"id":444,"name":"skilling","sync":false}
            ]}
            """);
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string Props(string name, long id, string body)
    {
        var path = Path.Combine(_dir, $"{name}-{id}.properties");
        File.WriteAllText(path, body, Encoding.Latin1);
        return path;
    }

    [Fact]
    public void FindsFirstProfileWithThatName_ById()
    {
        Assert.EndsWith("skilling-222.properties", RuneLiteProfiles.FindSettingsFile("skilling", out var synced, Json));
        Assert.False(synced);
        RuneLiteProfiles.FindSettingsFile("synced one", out synced, Json);
        Assert.True(synced);
        Assert.Null(RuneLiteProfiles.FindSettingsFile("nope", out _, Json));
    }

    [Fact]
    public void TurnsChromeOff_ChangingOnlyThatLine_AndKeepingBytesAndLineEndings()
    {
        var original = "#RuneLite configuration\r\n#Tue Jul 14 00:44:35 EDT 2026\r\n" +
                       "runelite.uiEnableCustomChrome=true\r\nloot.note=caf\u00e9 \\u00e9\r\nrunelite.lockWindowSize=true\r\n";
        var path = Props("skilling", 222, original);
        var orphan = Props("skilling", 999, original);

        Assert.True(RuneLiteProfiles.DisableCustomChrome("skilling", Json));

        Assert.Equal(original.Replace("uiEnableCustomChrome=true", "uiEnableCustomChrome=false"),
            File.ReadAllText(path, Encoding.Latin1));
        Assert.Equal(original, File.ReadAllText(orphan, Encoding.Latin1));
        Assert.False(File.Exists(path + ".altar.tmp"));
    }

    [Fact]
    public void AlreadyOff_LeavesFileUntouched()
    {
        var path = Props("raids-1", 111, "a=1\nrunelite.uiEnableCustomChrome=false\n");
        var before = File.GetLastWriteTimeUtc(path);

        Assert.False(RuneLiteProfiles.DisableCustomChrome("raids-1", Json));
        Assert.Equal(before, File.GetLastWriteTimeUtc(path));
    }

    [Fact]
    public void MissingKey_IsAddedAsOff_BecauseRuneLiteDefaultsToOn()
    {
        var path = Props("raids-1", 111, "a=1\nb=2\n");
        Assert.True(RuneLiteProfiles.DisableCustomChrome("raids-1", Json));
        Assert.Equal("a=1\nb=2\nrunelite.uiEnableCustomChrome=false\n", File.ReadAllText(path, Encoding.Latin1));
    }

    [Fact]
    public void SimilarKeyIsNotMistakenForIt()
    {
        var path = Props("raids-1", 111, "runelite.uiEnableCustomChromeX=true\n");
        RuneLiteProfiles.DisableCustomChrome("raids-1", Json);
        Assert.Contains("runelite.uiEnableCustomChromeX=true", File.ReadAllText(path));
        Assert.Contains("runelite.uiEnableCustomChrome=false", File.ReadAllText(path));
    }

    [Fact]
    public void UnknownProfile_Throws()
    {
        Assert.Throws<FileNotFoundException>(() => RuneLiteProfiles.DisableCustomChrome("nope", Json));
    }
}
