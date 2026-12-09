using Altar.Core.Model;
using Altar.Core.Storage;
using Altar.Core.Tracking;
using Xunit;

namespace Altar.Tests;

public class RunningClientsTests
{
    private static readonly DateTime T0 = new(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);

    private static FakeSystem Sys(params (int pid, string title)[] clients)
    {
        var s = new FakeSystem();
        foreach (var (pid, title) in clients)
        {
            s.Procs.Add(new ProcInfo(pid, 1, "RuneLite.exe"));
            s.Wins.Add(new WindowInfo(new IntPtr(pid * 10), pid, ClientTracker.WindowClass, title));
        }
        return s;
    }

    [Fact]
    public void Keeps_live_clients_with_matching_start_and_a_game_window()
    {
        var sys = Sys((200, "RuneLite - alt1"), (201, "RuneLite"), (202, ClientTracker.SplashTitle));
        var records = new[]
        {
            new RunningClient(Guid.NewGuid(), Guid.NewGuid(), 200, T0),
            new RunningClient(Guid.NewGuid(), Guid.NewGuid(), 201, T0.AddMinutes(-5)),
            new RunningClient(Guid.NewGuid(), Guid.NewGuid(), 202, T0),
            new RunningClient(Guid.NewGuid(), Guid.NewGuid(), 999, T0),
        };

        var still = RunningClients.StillRunning(records, sys, _ => T0.AddMilliseconds(400));

        var only = Assert.Single(still);
        Assert.Equal(200, only.Record.ClientPid);
        Assert.Equal(new IntPtr(2000), only.Window);
    }

    [Fact]
    public void Unreadable_start_time_is_not_adopted()
    {
        var sys = Sys((200, "RuneLite"));
        var still = RunningClients.StillRunning(new[] { new RunningClient(Guid.NewGuid(), Guid.NewGuid(), 200, T0) }, sys, _ => null);
        Assert.Empty(still);
    }

    [Fact]
    public void Save_and_load_round_trip_and_bad_files_mean_none()
    {
        var dir = Directory.CreateTempSubdirectory("altar-running-");
        try
        {
            var path = Path.Combine(dir.FullName, RunningClients.FileName);
            Assert.Empty(RunningClients.Load(path));

            var rec = new RunningClient(Guid.NewGuid(), Guid.NewGuid(), 4242, T0);
            RunningClients.Save(path, new[] { rec });
            Assert.Equal(rec, Assert.Single(RunningClients.Load(path)));

            File.WriteAllText(path, "{ not json");
            Assert.Empty(RunningClients.Load(path));
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void Real_process_start_time_is_readable()
    {
        var me = System.Diagnostics.Process.GetCurrentProcess();
        Assert.Equal(me.StartTime.ToUniversalTime(), RunningClients.ProcessStartUtc(me.Id));
        Assert.Null(RunningClients.ProcessStartUtc(-1));
    }

    [Fact]
    public void Entry_ids_survive_save_and_load()
    {
        var dir = Directory.CreateTempSubdirectory("altar-store-");
        try
        {
            var store = new DataStore(Path.Combine(dir.FullName, DataStore.FileName), new DpapiSecretProtector());
            var data = new AltarData();
            var launcher = new Launcher { Name = "L" };
            var entry = launcher.AddEntry(Guid.NewGuid(), Guid.NewGuid());
            data.Launchers.Add(launcher);
            store.Save(data);
            Assert.Equal(entry.Id, store.Load().Launchers[0].Entries[0].Id);
        }
        finally { dir.Delete(true); }
    }
}
