using Altar.Core.Launching;
using Altar.Core.Model;

namespace Altar;

public static class ProfileCopies
{
    private static AltarData Data => App.Instance.Data;
    private static RuneLiteHome Home => App.Instance.RuneLiteHome;

    private static Profile Source(Launcher launcher) =>
        Data.CopySourceOf(launcher) ?? throw new InvalidOperationException(
            launcher.CopyFromProfileId is null ? $"{launcher.Name} doesn't make profile copies."
                : $"{launcher.Name}'s source profile was deleted: pick another under ⋯ → Profile copies.");

    public static string Create(Launcher launcher, string accountName)
    {
        var source = Source(launcher);
        Home.EnsureLinks();
        return Home.CreateCopy(RuneLiteHome.CopyName(launcher.Name, accountName), Home.SourceSettingsFile(source.Name));
    }

    public static void Convert(Launcher launcher, LauncherEntry entry)
    {
        var name = Create(launcher, Data.AccountOf(entry)?.DisplayName ?? "slot");
        entry.ProfileCopy = name;
        entry.ProfileId = launcher.CopyFromProfileId!.Value;
    }

    public static void EnsureExists(Launcher launcher, LauncherEntry entry)
    {
        if (entry.ProfileCopy is not { } name || Home.HasCopy(name)) return;
        var source = Source(launcher);
        Home.EnsureLinks();
        var made = Home.CreateCopy(name, Home.SourceSettingsFile(source.Name));
        AltarLog.Info($"Profile copy '{name}' was missing; made it again from '{source.Name}'");
        if (made != name) { entry.ProfileCopy = made; App.Instance.Save(); }
    }

    public static void Reset(Launcher launcher, LauncherEntry entry)
    {
        var source = Source(launcher);
        if (!Home.HasCopy(entry.ProfileCopy!)) { EnsureExists(launcher, entry); return; }
        Home.ResetCopy(entry.ProfileCopy!, Home.SourceSettingsFile(source.Name));
    }

    public static void Delete(LauncherEntry entry)
    {
        if (entry.ProfileCopy is not { } name) return;
        try { Home.DeleteCopy(name); }
        catch (Exception ex) { AltarLog.Error($"Couldn't delete profile copy '{name}': {ex.Message}"); }
    }
}
