using Altar.Core.Launching;
using Xunit;

namespace Altar.Tests;

public class CredentialsFileTests
{
    private const string Sample =
        "#Do not share this file with anyone\n" +
        "#Sun Dec 13 07:59:46 EST 2026\n" +
        "JX_CHARACTER_ID=1234567\n" +
        "JX_SESSION_ID=fake-session-abc\n" +
        "JX_REFRESH_TOKEN=fake-refresh\n" +
        "JX_DISPLAY_NAME=Some Name\n" +
        "JX_ACCESS_TOKEN=fake.access\\=token\n";

    [Fact]
    public void Reads_all_values()
    {
        var a = CredentialsFile.Parse(Sample);
        Assert.Equal("Some Name", a.DisplayName);
        Assert.Equal("1234567", a.CharacterId);
        Assert.Equal("fake-session-abc", a.SessionId);
        Assert.Equal("fake.access=token", a.AccessToken);
        Assert.Equal("fake-refresh", a.RefreshToken);
        Assert.Empty(CredentialsFile.MissingRequired(a));
    }

    [Fact]
    public void Handles_crlf_colons_spaces_and_unicode_escapes()
    {
        var a = CredentialsFile.Parse("JX_DISPLAY_NAME : Caf\\u00e9 Guy\r\nJX_CHARACTER_ID:42\r\n  ! comment\r\nJX_SESSION_ID   abc\\:def\r\n");
        Assert.Equal("Café Guy", a.DisplayName);
        Assert.Equal("42", a.CharacterId);
        Assert.Equal("abc:def", a.SessionId);
        Assert.Equal("", a.AccessToken);
    }

    [Fact]
    public void Joins_continued_lines()
    {
        var p = CredentialsFile.ParseProperties("JX_SESSION_ID=abc\\\n    def\nx=a\\\\\ny=2\n");
        Assert.Equal("abcdef", p["JX_SESSION_ID"]);
        Assert.Equal("a\\", p["x"]);
        Assert.Equal("2", p["y"]);
    }

    [Fact]
    public void Reports_missing_required_values()
    {
        var a = CredentialsFile.Parse("JX_SESSION_ID=abc\nJX_DISPLAY_NAME=\n");
        Assert.Equal(new[] { "JX_DISPLAY_NAME", "JX_CHARACTER_ID" }, CredentialsFile.MissingRequired(a));
    }

    [Fact]
    public void Reads_a_file_from_disk()
    {
        var path = Path.Combine(Path.GetTempPath(), $"altar-creds-{Guid.NewGuid():N}.properties");
        try
        {
            File.WriteAllText(path, Sample);
            Assert.Equal("fake-session-abc", CredentialsFile.Read(path).SessionId);
        }
        finally { File.Delete(path); }
    }
}
