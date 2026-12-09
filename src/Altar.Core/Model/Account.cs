namespace Altar.Core.Model;

public sealed class Account
{
    public Guid Id { get; init; } = Guid.NewGuid();

    public string DisplayName { get; set; } = "";

    public string CharacterId { get; set; } = "";

    public string SessionId { get; set; } = "";

    public string AccessToken { get; set; } = "";

    public string RefreshToken { get; set; } = "";

    public bool HasRequiredValues =>
        !string.IsNullOrWhiteSpace(DisplayName) &&
        !string.IsNullOrWhiteSpace(CharacterId) &&
        !string.IsNullOrWhiteSpace(SessionId);

    public IReadOnlyDictionary<string, string> LaunchEnvironment()
    {
        var env = new Dictionary<string, string>
        {
            ["JX_DISPLAY_NAME"] = DisplayName,
            ["JX_CHARACTER_ID"] = CharacterId,
            ["JX_SESSION_ID"] = SessionId,
        };
        if (!string.IsNullOrWhiteSpace(AccessToken)) env["JX_ACCESS_TOKEN"] = AccessToken;
        if (!string.IsNullOrWhiteSpace(RefreshToken)) env["JX_REFRESH_TOKEN"] = RefreshToken;
        return env;
    }

    public override string ToString() => $"Account '{DisplayName}' ({Id})";
}
