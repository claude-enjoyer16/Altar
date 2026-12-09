using Altar.Core.Model;

namespace Altar.Tests;

public class ModelTests
{
    [Fact]
    public void Launcher_RejectsSameAccountTwice()
    {
        var launcher = new Launcher { Name = "L" };
        var accountId = Guid.NewGuid();
        launcher.AddEntry(accountId, Guid.NewGuid());

        Assert.Throws<InvalidOperationException>(() => launcher.AddEntry(accountId, Guid.NewGuid()));
        Assert.Single(launcher.Entries);
    }

    [Fact]
    public void SameAccount_CanBeInManyLaunchers_WithDifferentProxies()
    {
        var accountId = Guid.NewGuid();
        var a = new Launcher();
        var b = new Launcher();
        a.AddEntry(accountId, Guid.NewGuid(), Guid.NewGuid());
        b.AddEntry(accountId, Guid.NewGuid(), Guid.NewGuid());

        Assert.NotEqual(a.Entries[0].ProxyId, b.Entries[0].ProxyId);
    }

    [Fact]
    public void Launcher_KeepsEntryOrder()
    {
        var launcher = new Launcher();
        var ids = Enumerable.Range(0, 4).Select(_ => Guid.NewGuid()).ToList();
        foreach (var id in ids) launcher.AddEntry(id, Guid.NewGuid());

        Assert.Equal(ids, launcher.Entries.Select(e => e.AccountId!.Value));
    }

    [Fact]
    public void Account_ToString_DoesNotLeakSecrets()
    {
        var acc = new Account
        {
            DisplayName = "Alt",
            SessionId = "fake-session",
            AccessToken = "fake-access",
            RefreshToken = "fake-refresh",
        };
        var s = acc.ToString();
        Assert.DoesNotContain("fake-", s);
        Assert.Contains("Alt", s);
    }
}

public class GhostAndLaunchValueTests
{
    private static (AltarData data, Account acc, Launcher a, Launcher b) TwoLaunchersSharingAnAccount()
    {
        var data = new AltarData();
        var acc = new Account { DisplayName = "Alt1" };
        data.Accounts.Add(acc);
        var a = new Launcher { Name = "A" };
        var b = new Launcher { Name = "B" };
        var proxyId = Guid.NewGuid();
        a.AddEntry(acc.Id, Guid.NewGuid(), proxyId).Placement = new WindowPlacement(1, 2, 3, 4);
        b.AddEntry(acc.Id, Guid.NewGuid());
        data.Launchers.AddRange(new[] { a, b, new Launcher { Name = "Unrelated" } });
        return (data, acc, a, b);
    }

    [Fact]
    public void LaunchersUsingAccount_ListsOnlyThoseThatUseIt()
    {
        var (data, acc, a, b) = TwoLaunchersSharingAnAccount();
        Assert.Equal(new[] { a, b }, data.LaunchersUsingAccount(acc.Id));
    }

    [Fact]
    public void DeleteAccount_LeavesGhostSlots_KeepingProfileProxyAndPlacement()
    {
        var (data, acc, a, b) = TwoLaunchersSharingAnAccount();
        var profileId = a.Entries[0].ProfileId;
        var proxyId = a.Entries[0].ProxyId;

        data.DeleteAccount(acc.Id);

        Assert.Empty(data.Accounts);
        Assert.True(a.Entries[0].IsGhost);
        Assert.True(b.Entries[0].IsGhost);
        Assert.Equal(profileId, a.Entries[0].ProfileId);
        Assert.Equal(proxyId, a.Entries[0].ProxyId);
        Assert.Equal(new WindowPlacement(1, 2, 3, 4), a.Entries[0].Placement);
        Assert.False(a.CanLaunch);
    }

    [Fact]
    public void GhostSlot_CanBeFilledOrRemoved_ThenLauncherCanLaunch()
    {
        var (data, acc, a, b) = TwoLaunchersSharingAnAccount();
        data.DeleteAccount(acc.Id);

        a.AssignAccount(a.Entries[0], Guid.NewGuid());
        Assert.True(a.CanLaunch);

        b.Entries.RemoveAt(0);
        Assert.False(b.HasGhosts);
    }

    [Fact]
    public void AssignAccount_RejectsAccountAlreadyInLauncher()
    {
        var launcher = new Launcher();
        var taken = Guid.NewGuid();
        launcher.AddEntry(taken, Guid.NewGuid());
        var ghost = launcher.AddEntry(Guid.NewGuid(), Guid.NewGuid());
        ghost.AccountId = null;

        Assert.Throws<InvalidOperationException>(() => launcher.AssignAccount(ghost, taken));
        Assert.True(ghost.IsGhost);
    }

    [Fact]
    public void LaunchEnvironment_HasThreeRequiredValues_AndSkipsBlankTokens()
    {
        var acc = new Account { DisplayName = "Alt", CharacterId = "42", SessionId = "fake-session" };
        Assert.True(acc.HasRequiredValues);

        var env = acc.LaunchEnvironment();
        Assert.Equal(new[] { "JX_CHARACTER_ID", "JX_DISPLAY_NAME", "JX_SESSION_ID" }, env.Keys.OrderBy(k => k));

        acc.AccessToken = "fake-access";
        Assert.Equal("fake-access", acc.LaunchEnvironment()["JX_ACCESS_TOKEN"]);
    }

    [Fact]
    public void Account_MissingSessionId_IsNotLaunchable()
    {
        Assert.False(new Account { DisplayName = "Alt", CharacterId = "42" }.HasRequiredValues);
    }
}
