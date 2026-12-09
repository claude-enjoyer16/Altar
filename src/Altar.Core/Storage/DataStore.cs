using System.Text.Json;
using Altar.Core.Model;

namespace Altar.Core.Storage;

public sealed class DataStore
{
    public const string FileName = "altar.json";
    private const int CurrentVersion = 1;

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    private readonly ISecretProtector _protector;

    public string FilePath { get; }

    public DataStore(string filePath, ISecretProtector protector)
    {
        FilePath = filePath;
        _protector = protector;
    }

    public static DataStore Default() =>
        new(Path.Combine(AppContext.BaseDirectory, FileName), new DpapiSecretProtector());

    public AltarData Load()
    {
        if (!File.Exists(FilePath)) return new AltarData();

        var file = JsonSerializer.Deserialize<StoredFile>(File.ReadAllText(FilePath), Json)
                   ?? throw new InvalidDataException("Data file is empty.");
        if (file.Version > CurrentVersion)
            throw new InvalidDataException($"Data file version {file.Version} is newer than this Altar supports.");

        return new AltarData
        {
            Settings = file.Settings ?? new Settings(),
            Accounts = file.Accounts.Select(a => new Account
            {
                Id = a.Id,
                DisplayName = a.DisplayName,
                CharacterId = a.CharacterId,
                SessionId = _protector.Unprotect(a.SessionIdEnc),
                AccessToken = _protector.Unprotect(a.AccessTokenEnc),
                RefreshToken = _protector.Unprotect(a.RefreshTokenEnc),
            }).ToList(),
            Profiles = file.Profiles,
            Proxies = file.Proxies,
            Launchers = file.Launchers,
            Presets = file.Presets ?? new(),
        };
    }

    public void Save(AltarData data)
    {
        var file = new StoredFile
        {
            Version = CurrentVersion,
            Settings = data.Settings,
            Accounts = data.Accounts.Select(a => new StoredAccount
            {
                Id = a.Id,
                DisplayName = a.DisplayName,
                CharacterId = a.CharacterId,
                SessionIdEnc = _protector.Protect(a.SessionId),
                AccessTokenEnc = _protector.Protect(a.AccessToken),
                RefreshTokenEnc = _protector.Protect(a.RefreshToken),
            }).ToList(),
            Profiles = data.Profiles,
            Proxies = data.Proxies,
            Launchers = data.Launchers,
            Presets = data.Presets,
        };

        var dir = Path.GetDirectoryName(Path.GetFullPath(FilePath))!;
        Directory.CreateDirectory(dir);
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(file, Json));
        File.Move(tmp, FilePath, overwrite: true);
    }

    private sealed class StoredFile
    {
        public int Version { get; set; }
        public Settings? Settings { get; set; }
        public List<StoredAccount> Accounts { get; set; } = new();
        public List<Profile> Profiles { get; set; } = new();
        public List<Proxy> Proxies { get; set; } = new();
        public List<Launcher> Launchers { get; set; } = new();
        public List<WindowPreset>? Presets { get; set; } = new();
    }

    private sealed class StoredAccount
    {
        public Guid Id { get; set; }
        public string DisplayName { get; set; } = "";
        public string CharacterId { get; set; } = "";
        public string SessionIdEnc { get; set; } = "";
        public string AccessTokenEnc { get; set; } = "";
        public string RefreshTokenEnc { get; set; } = "";
    }
}
