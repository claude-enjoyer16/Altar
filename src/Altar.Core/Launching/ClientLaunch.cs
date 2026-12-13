using System.Diagnostics;
using Altar.Core.Model;

namespace Altar.Core.Launching;

public static class ClientLaunch
{
    private static readonly string[] JxVariables =
    {
        "JX_DISPLAY_NAME", "JX_CHARACTER_ID", "JX_SESSION_ID", "JX_ACCESS_TOKEN", "JX_REFRESH_TOKEN",
    };

    public static ProcessStartInfo BuildStartInfo(string runeLitePath, Account account, string? profileName, int? socksPort = null, string? userHome = null, double? scale = null, bool java2DAccelOff = false)
    {
        var psi = new ProcessStartInfo(runeLitePath)
        {
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(runeLitePath) ?? "",
        };

        foreach (var name in JxVariables) psi.Environment.Remove(name);
        foreach (var (name, value) in account.LaunchEnvironment()) psi.Environment[name] = value;

        if (socksPort is { } port)
        {
            psi.ArgumentList.Add("-J");
            psi.ArgumentList.Add("-DsocksProxyHost=127.0.0.1");
            psi.ArgumentList.Add("-J");
            psi.ArgumentList.Add("-DsocksProxyPort=" + port);
        }

        if (userHome != null)
        {
            psi.ArgumentList.Add("-J");
            psi.ArgumentList.Add("-Duser.home=" + userHome);
        }

        if (scale is { } sc)
            psi.ArgumentList.Add("--scale=" + sc.ToString(System.Globalization.CultureInfo.InvariantCulture));

        if (java2DAccelOff)
            psi.ArgumentList.Add("--hw-accel=OFF");

        if (!string.IsNullOrWhiteSpace(profileName))
            psi.ArgumentList.Add("--profile=" + profileName);

        return psi;
    }

    public static Process StartLauncherClient(string runeLitePath, Account account, string profileName, Proxy? proxy,
        RuneLiteHome? home = null, double? scale = null, bool java2DAccelOff = false)
    {
        home?.EnsureLinks();
        try { RuneLiteProfiles.DisableCustomChrome(profileName, home?.ProfilesJson); }
        catch (Exception ex) { AltarLog.Error($"Couldn't turn off custom chrome in profile '{profileName}': {ex.Message}"); }
        return Start(runeLitePath, account, profileName, proxy, home, scale, java2DAccelOff);
    }

    public static Process Start(string runeLitePath, Account account, string? profileName, Proxy? proxy = null, RuneLiteHome? home = null, double? scale = null, bool java2DAccelOff = false)
    {
        if (!account.HasRequiredValues)
            throw new InvalidOperationException($"{account.DisplayName}: session ID, display name and character ID are all required.");
        if (!File.Exists(runeLitePath))
            throw new FileNotFoundException($"RuneLite not found at {runeLitePath}. Check Settings.");

        var profile = string.IsNullOrWhiteSpace(profileName) ? "(no profile)" : $"profile '{profileName}'" + (home != null ? " (Altar's RuneLite folder)" : "") +
                      (scale is { } s ? $", scale {s.ToString(System.Globalization.CultureInfo.InvariantCulture)}" : "") +
                      (java2DAccelOff ? ", Java 2D acceleration off" : "");
        var via = proxy is null ? "no proxy" : $"proxy '{proxy.Name}' (port {proxy.Port})";
        try
        {
            var process = Process.Start(BuildStartInfo(runeLitePath, account, profileName, proxy?.Port, home?.Root, scale, java2DAccelOff))
                          ?? throw new InvalidOperationException("Process.Start returned nothing.");
            AltarLog.Info($"Launched '{account.DisplayName}' with {profile}, {via}, pid {process.Id}");
            return process;
        }
        catch (Exception ex)
        {
            AltarLog.Error($"Launch failed for '{account.DisplayName}' with {profile}, {via}: {ex.Message}");
            throw;
        }
    }
}
