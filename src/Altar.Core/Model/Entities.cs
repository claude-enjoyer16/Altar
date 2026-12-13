namespace Altar.Core.Model;

public sealed class Profile
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Name { get; set; } = "";

    public override string ToString() => $"Profile '{Name}'";
}

public sealed class Proxy
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Name { get; set; } = "";

    public int Port { get; set; }

    public string StartFilePath { get; set; } = "";

    public override string ToString() => $"Proxy '{Name}' (127.0.0.1:{Port})";
}

public sealed record WindowPlacement(int X, int Y, int Width, int Height);

public sealed class LauncherEntry
{
    public Guid Id { get; init; } = Guid.NewGuid();

    public Guid? AccountId { get; set; }

    public bool IsGhost => AccountId is null;
    public Guid ProfileId { get; set; }

    public string? ProfileCopy { get; set; }

    public bool HasOwnCopy => ProfileCopy is not null;

    public Guid? ProxyId { get; set; }

    public double? Scale { get; set; }

    public const double MinScale = 0.5, MaxScale = 4;

    public static bool TryParseScale(string? text, out double? scale)
    {
        scale = null;
        text = text?.Trim().Replace(',', '.');
        if (string.IsNullOrEmpty(text)) return true;
        if (!double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v)
            || double.IsNaN(v) || v < MinScale || v > MaxScale) return false;
        scale = Math.Round(v, 2);
        return true;
    }

    public WindowPlacement? Placement { get; set; }
}

public sealed class Launcher
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public List<LauncherEntry> Entries { get; init; } = new();

    public Guid? CopyFromProfileId { get; set; }

    public bool IsHotbar { get; set; }

    public bool ContainsAccount(Guid accountId) => Entries.Any(e => e.AccountId == accountId);

    public bool HasGhosts => Entries.Any(e => e.IsGhost);

    public bool CanLaunch => Entries.Count > 0 && !HasGhosts;

    public void AssignAccount(LauncherEntry entry, Guid accountId)
    {
        if (!Entries.Contains(entry))
            throw new ArgumentException("Entry is not in this launcher.", nameof(entry));
        if (entry.AccountId == accountId) return;
        if (!IsHotbar && ContainsAccount(accountId))
            throw new InvalidOperationException("That account is already in this launcher.");
        entry.AccountId = accountId;
    }

    public LauncherEntry AddEntry(Guid accountId, Guid profileId, Guid? proxyId = null)
    {
        if (!IsHotbar && ContainsAccount(accountId))
            throw new InvalidOperationException("That account is already in this launcher.");
        var entry = new LauncherEntry { AccountId = accountId, ProfileId = profileId, ProxyId = proxyId };
        Entries.Add(entry);
        return entry;
    }

    public void MoveEntry(LauncherEntry entry, int delta)
    {
        var from = Entries.IndexOf(entry);
        var to = from + delta;
        if (from < 0 || to < 0 || to >= Entries.Count) return;
        Entries.RemoveAt(from);
        Entries.Insert(to, entry);
    }

    public override string ToString() => $"Launcher '{Name}' ({Entries.Count} entries)";
}

public sealed class Settings
{
    public static string DefaultRuneLitePath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RuneLite", "RuneLite.exe");

    public string RuneLitePath { get; set; } = DefaultRuneLitePath;

    public int LaunchDelaySeconds { get; set; } = 10;

    public int HangSeconds { get; set; } = 5;

    public bool AltDragEnabled { get; set; } = true;

    public bool AltDragLiveResize { get; set; }

    public bool Java2DAccelerationOff { get; set; } = true;

    public WindowPlacement? AltarWindow { get; set; }

    public bool AltarWindowMaximized { get; set; }
}

public sealed class AltarData
{
    public Settings Settings { get; init; } = new();
    public List<Account> Accounts { get; init; } = new();
    public List<Profile> Profiles { get; init; } = new();
    public List<Proxy> Proxies { get; init; } = new();
    public List<Launcher> Launchers { get; init; } = new();
    public List<WindowPreset> Presets { get; init; } = new();

    public Launcher Hotbar
    {
        get
        {
            var h = Launchers.FirstOrDefault(l => l.IsHotbar);
            if (h == null) Launchers.Add(h = new Launcher { Name = "Quick launch hotbar", IsHotbar = true });
            return h;
        }
    }

    public IEnumerable<Launcher> UserLaunchers => Launchers.Where(l => !l.IsHotbar);

    public IReadOnlyList<Launcher> LaunchersUsingAccount(Guid accountId) =>
        Launchers.Where(l => l.ContainsAccount(accountId)).ToList();

    public void DeleteAccount(Guid accountId)
    {
        Accounts.RemoveAll(a => a.Id == accountId);
        foreach (var entry in Launchers.SelectMany(l => l.Entries).Where(e => e.AccountId == accountId))
            entry.AccountId = null;
    }

    public bool MoveAccount(Account account, int delta)
    {
        var from = Accounts.IndexOf(account);
        var to = from + delta;
        if (from < 0 || to < 0 || to >= Accounts.Count) return false;
        Accounts.RemoveAt(from);
        Accounts.Insert(to, account);
        return true;
    }

    public IReadOnlyList<Launcher> LaunchersUsingProfile(Guid profileId) =>
        Launchers.Where(l => l.CopyFromProfileId == profileId ||
                             l.Entries.Any(e => !e.HasOwnCopy && e.ProfileId == profileId)).ToList();

    public IReadOnlyList<Launcher> LaunchersUsingProxy(Guid proxyId) =>
        Launchers.Where(l => l.Entries.Any(e => e.ProxyId == proxyId)).ToList();

    public void DeleteProfile(Guid profileId) => Profiles.RemoveAll(p => p.Id == profileId);

    public void DeleteProxy(Guid proxyId) => Proxies.RemoveAll(p => p.Id == proxyId);

    public Account? AccountOf(LauncherEntry e) => e.AccountId is { } id ? Accounts.FirstOrDefault(a => a.Id == id) : null;
    public Profile? ProfileOf(LauncherEntry e) => Profiles.FirstOrDefault(p => p.Id == e.ProfileId);
    public Profile? CopySourceOf(Launcher l) => l.CopyFromProfileId is { } id ? Profiles.FirstOrDefault(p => p.Id == id) : null;
    public Proxy? ProxyOf(LauncherEntry e) => e.ProxyId is { } id ? Proxies.FirstOrDefault(p => p.Id == id) : null;

    public string? EntryProblem(LauncherEntry e)
    {
        if (e.IsGhost) return "Account deleted: pick an account";
        if (AccountOf(e) is not { } account) return "Account missing: pick an account";
        if (!account.HasRequiredValues) return "Account is missing its JX_ values";
        if (!e.HasOwnCopy && ProfileOf(e) is null) return "Profile deleted: pick a profile";
        if (e.ProxyId is not null && ProxyOf(e) is null) return "Proxy deleted: pick a proxy";
        return null;
    }
}
