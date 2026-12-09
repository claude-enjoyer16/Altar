using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;

namespace Altar.Core.Launching;

public sealed class RuneLiteHome
{
    public string Root { get; }

    public string MainRuneLite { get; }

    public string RuneLiteDir => Path.Combine(Root, ".runelite");
    public string ProfilesDir => Path.Combine(RuneLiteDir, "profiles2");
    public string ProfilesJson => Path.Combine(ProfilesDir, "profiles.json");

    public RuneLiteHome(string root, string mainRuneLite)
    {
        Root = root;
        MainRuneLite = mainRuneLite;
    }

    public static RuneLiteHome Default() => new(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Altar", "RuneLiteHome"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".runelite"));

    private static bool KeepOwn(string name) =>
        name.StartsWith("profiles2", StringComparison.OrdinalIgnoreCase) || name.Equals("logs", StringComparison.OrdinalIgnoreCase);

    public void EnsureLinks()
    {
        Directory.CreateDirectory(ProfilesDir);
        if (!Directory.Exists(MainRuneLite)) return;

        foreach (var dir in Directory.GetDirectories(MainRuneLite))
        {
            var name = Path.GetFileName(dir);
            var link = Path.Combine(RuneLiteDir, name);
            if (KeepOwn(name) || Directory.Exists(link) || File.Exists(link)) continue;
            CreateJunction(link, dir);
        }
        foreach (var file in Directory.GetFiles(MainRuneLite))
        {
            var name = Path.GetFileName(file);
            var link = Path.Combine(RuneLiteDir, name);
            if (KeepOwn(name) || File.Exists(link) || Directory.Exists(link)) continue;
            if (!CreateHardLink(link, file, IntPtr.Zero))
            {
                File.Copy(file, link);
                AltarLog.Info($"Couldn't link {name} into Altar's RuneLite folder (error {Marshal.GetLastWin32Error()}); copied it");
            }
        }
    }

    private static void CreateJunction(string link, string target)
    {
        var psi = new ProcessStartInfo("cmd.exe") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        psi.ArgumentList.Add("/c");
        psi.ArgumentList.Add("mklink");
        psi.ArgumentList.Add("/J");
        psi.ArgumentList.Add(link);
        psi.ArgumentList.Add(target);
        using var p = Process.Start(psi)!;
        var err = p.StandardError.ReadToEnd();
        p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        if (p.ExitCode != 0 || !Directory.Exists(link))
            throw new IOException($"Couldn't link {Path.GetFileName(link)} into Altar's RuneLite folder: {err.Trim()}");
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateHardLink(string fileName, string existingFileName, IntPtr securityAttributes);

    public string SourceSettingsFile(string profileName)
    {
        var file = RuneLiteProfiles.FindSettingsFile(profileName, out _, Path.Combine(MainRuneLite, "profiles2", "profiles.json"))
                   ?? throw new FileNotFoundException($"Profile '{profileName}' isn't in RuneLite's profile list.");
        return File.Exists(file) ? file : throw new FileNotFoundException($"Profile '{profileName}' has no settings file ({file}).");
    }

    public static string CopyName(string launcherName, string accountName)
    {
        var name = $"{launcherName.Trim()} - {accountName.Trim()}";
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return name.TrimStart('$', ' ');
    }

    public IReadOnlyList<string> Names() => RuneLiteProfiles.ReadNames(ProfilesJson);

    public bool HasCopy(string name) => RuneLiteProfiles.FindSettingsFile(name, out _, ProfilesJson) is { } f && File.Exists(f);

    public string CreateCopy(string wantedName, string sourceSettingsFile)
    {
        if (!File.Exists(sourceSettingsFile))
            throw new FileNotFoundException($"The source profile's settings file is missing: {sourceSettingsFile}");
        Directory.CreateDirectory(ProfilesDir);
        return WithLock(() =>
        {
            var root = ReadJson();
            var profiles = (JsonArray)root["profiles"]!;
            var taken = profiles.Select(p => (string?)p?["name"]).Where(n => n != null).ToHashSet(StringComparer.Ordinal);
            var name = wantedName;
            for (var i = 2; taken.Contains(name); i++) name = $"{wantedName} ({i})";

            var id = Math.Max(DateTime.UtcNow.Ticks, profiles.Select(p => (long?)p?["id"] ?? 0).DefaultIfEmpty(0).Max() + 1);
            File.Copy(sourceSettingsFile, SettingsPath(name, id), overwrite: true);
            profiles.Add(new JsonObject
            {
                ["id"] = id, ["name"] = name, ["sync"] = false, ["active"] = false, ["rev"] = -1,
                ["defaultForRsProfiles"] = new JsonArray(),
            });
            WriteJson(root);
            AltarLog.Info($"Created profile copy '{name}' in Altar's RuneLite folder");
            return name;
        });
    }

    public void ResetCopy(string name, string sourceSettingsFile)
    {
        if (!File.Exists(sourceSettingsFile))
            throw new FileNotFoundException($"The source profile's settings file is missing: {sourceSettingsFile}");
        WithLock(() =>
        {
            var file = RuneLiteProfiles.FindSettingsFile(name, out _, ProfilesJson)
                       ?? throw new FileNotFoundException($"Profile copy '{name}' isn't in Altar's RuneLite folder.");
            var tmp = file + ".altar.tmp";
            File.Copy(sourceSettingsFile, tmp, overwrite: true);
            File.Move(tmp, file, overwrite: true);
            AltarLog.Info($"Reset profile copy '{name}' from its source");
            return 0;
        });
    }

    public void DeleteCopy(string name)
    {
        if (!File.Exists(ProfilesJson)) return;
        WithLock(() =>
        {
            var root = ReadJson();
            var profiles = (JsonArray)root["profiles"]!;
            foreach (var p in profiles.Where(p => (string?)p?["name"] == name).ToList())
            {
                var file = SettingsPath(name, (long?)p!["id"] ?? 0);
                if (File.Exists(file)) File.Delete(file);
                profiles.Remove(p);
            }
            WriteJson(root);
            AltarLog.Info($"Deleted profile copy '{name}' from Altar's RuneLite folder");
            return 0;
        });
    }

    private string SettingsPath(string name, long id) => Path.Combine(ProfilesDir, $"{name}-{id}.properties");

    private JsonObject ReadJson()
    {
        var root = File.Exists(ProfilesJson) ? JsonNode.Parse(File.ReadAllText(ProfilesJson)) as JsonObject : null;
        root ??= new JsonObject();
        if (root["profiles"] is not JsonArray) root["profiles"] = new JsonArray();
        return root;
    }

    private void WriteJson(JsonObject root)
    {
        var tmp = ProfilesJson + ".altar.tmp";
        File.WriteAllText(tmp, root.ToJsonString());
        File.Move(tmp, ProfilesJson, overwrite: true);
    }

    private T WithLock<T>(Func<T> work)
    {
        using var lck = new FileStream(Path.Combine(ProfilesDir, "profiles.lck"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (true)
        {
            try { lck.Lock(0, long.MaxValue); break; }
            catch (IOException) when (DateTime.UtcNow < deadline) { Thread.Sleep(50); }
        }
        try { return work(); }
        finally { lck.Unlock(0, long.MaxValue); }
    }
}
