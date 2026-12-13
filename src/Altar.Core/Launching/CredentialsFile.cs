using System.Text;
using Altar.Core.Model;

namespace Altar.Core.Launching;

public static class CredentialsFile
{
    public const string FileName = "credentials.properties";

    public static string DefaultPath =>
        Environment.GetEnvironmentVariable("ALTAR_CREDENTIALS_FILE") is { Length: > 0 } overridden ? overridden :
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".runelite", FileName);

    public static Account Read(string path) => Parse(File.ReadAllText(path, Encoding.Latin1));

    public static Account Parse(string text)
    {
        var values = ParseProperties(text);
        string Get(string key) => values.TryGetValue(key, out var v) ? v.Trim() : "";
        return new Account
        {
            DisplayName = Get("JX_DISPLAY_NAME"),
            CharacterId = Get("JX_CHARACTER_ID"),
            SessionId = Get("JX_SESSION_ID"),
            AccessToken = Get("JX_ACCESS_TOKEN"),
            RefreshToken = Get("JX_REFRESH_TOKEN"),
        };
    }

    public static IReadOnlyList<string> MissingRequired(Account a)
    {
        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(a.DisplayName)) missing.Add("JX_DISPLAY_NAME");
        if (string.IsNullOrWhiteSpace(a.CharacterId)) missing.Add("JX_CHARACTER_ID");
        if (string.IsNullOrWhiteSpace(a.SessionId)) missing.Add("JX_SESSION_ID");
        return missing;
    }

    public static Dictionary<string, string> ParseProperties(string text)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].TrimStart(' ', '\t', '\f');
            if (line.Length == 0 || line[0] == '#' || line[0] == '!') continue;
            while (EndsWithContinuation(line) && i + 1 < lines.Length)
                line = line[..^1] + lines[++i].TrimStart(' ', '\t', '\f');

            var sep = -1;
            for (var j = 0; j < line.Length; j++)
            {
                if (line[j] == '\\') { j++; continue; }
                if (line[j] is '=' or ':' or ' ' or '\t' or '\f') { sep = j; break; }
            }
            string key, value;
            if (sep < 0) { key = line; value = ""; }
            else
            {
                key = line[..sep];
                var k = sep;
                while (k < line.Length && line[k] is ' ' or '\t' or '\f') k++;
                if (k < line.Length && line[k] is '=' or ':') k++;
                while (k < line.Length && line[k] is ' ' or '\t' or '\f') k++;
                value = line[k..];
            }
            result[Unescape(key)] = Unescape(value);
        }
        return result;
    }

    private static bool EndsWithContinuation(string line)
    {
        var slashes = 0;
        for (var i = line.Length - 1; i >= 0 && line[i] == '\\'; i--) slashes++;
        return slashes % 2 == 1;
    }

    private static string Unescape(string s)
    {
        if (!s.Contains('\\')) return s;
        var sb = new StringBuilder(s.Length);
        for (var i = 0; i < s.Length; i++)
        {
            var c = s[i];
            if (c != '\\' || i + 1 >= s.Length) { sb.Append(c); continue; }
            var n = s[++i];
            switch (n)
            {
                case 't': sb.Append('\t'); break;
                case 'n': sb.Append('\n'); break;
                case 'r': sb.Append('\r'); break;
                case 'f': sb.Append('\f'); break;
                case 'u' when i + 4 < s.Length &&
                              int.TryParse(s.AsSpan(i + 1, 4), System.Globalization.NumberStyles.HexNumber, null, out var code):
                    sb.Append((char)code); i += 4; break;
                default: sb.Append(n); break;
            }
        }
        return sb.ToString();
    }
}
