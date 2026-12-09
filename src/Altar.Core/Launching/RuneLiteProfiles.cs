using System.Text.Json;

namespace Altar.Core.Launching;

public static class RuneLiteProfiles
{
    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".runelite", "profiles2", "profiles.json");

    public static IReadOnlyList<string> ReadNames(string? path = null)
    {
        path ??= DefaultPath;
        if (!File.Exists(path)) return Array.Empty<string>();

        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        if (!doc.RootElement.TryGetProperty("profiles", out var profiles) || profiles.ValueKind != JsonValueKind.Array)
            return Array.Empty<string>();

        return profiles.EnumerateArray()
            .Select(p => p.TryGetProperty("name", out var n) ? n.GetString() : null)
            .Where(n => !string.IsNullOrWhiteSpace(n) && !n!.StartsWith('$'))
            .Select(n => n!)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public const string CustomChromeKey = "runelite.uiEnableCustomChrome";

    public static string? FindSettingsFile(string profileName, out bool synced, string? profilesJsonPath = null)
    {
        synced = false;
        profilesJsonPath ??= DefaultPath;
        if (!File.Exists(profilesJsonPath)) return null;

        using var doc = JsonDocument.Parse(File.ReadAllText(profilesJsonPath));
        if (!doc.RootElement.TryGetProperty("profiles", out var profiles) || profiles.ValueKind != JsonValueKind.Array)
            return null;

        foreach (var p in profiles.EnumerateArray())
        {
            if (!p.TryGetProperty("name", out var n) || n.GetString() != profileName) continue;
            if (!p.TryGetProperty("id", out var id)) return null;
            synced = p.TryGetProperty("sync", out var s) && s.ValueKind == JsonValueKind.True;
            var dir = Path.GetDirectoryName(profilesJsonPath)!;
            return Path.Combine(dir, $"{profileName}-{id.GetRawText()}.properties");
        }
        return null;
    }

    public static bool DisableCustomChrome(string profileName, string? profilesJsonPath = null)
    {
        var file = FindSettingsFile(profileName, out var synced, profilesJsonPath);
        if (file == null)
            throw new FileNotFoundException($"Profile '{profileName}' isn't in RuneLite's profiles.json.");
        if (!File.Exists(file))
            throw new FileNotFoundException($"Settings file for profile '{profileName}' not found: {file}");

        var text = File.ReadAllText(file, System.Text.Encoding.Latin1);
        var newline = text.Contains("\r\n") ? "\r\n" : "\n";
        var lines = text.Split(newline).ToList();
        var endsWithNewline = lines.Count > 0 && lines[^1] == "";
        if (endsWithNewline) lines.RemoveAt(lines.Count - 1);

        var prefix = CustomChromeKey + "=";
        var index = lines.FindIndex(l => l.StartsWith(prefix, StringComparison.Ordinal));
        if (index >= 0 && lines[index] == prefix + "false") return false;

        if (index >= 0) lines[index] = prefix + "false";
        else lines.Add(prefix + "false");

        var tmp = file + ".altar.tmp";
        File.WriteAllText(tmp, string.Join(newline, lines) + (endsWithNewline ? newline : ""), System.Text.Encoding.Latin1);
        File.Move(tmp, file, overwrite: true);
        AltarLog.Info($"Turned off RuneLite custom window chrome in profile '{profileName}'" +
                      (synced ? " (profile is cloud-synced; RuneLite may undo this)" : ""));
        return true;
    }
}
