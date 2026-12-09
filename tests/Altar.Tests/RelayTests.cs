using System.Net;
using System.Net.Sockets;
using System.Text;
using Altar.Core.Launching;
using Altar.Core.Model;

namespace Altar.Tests;

internal sealed class FakeSocksRelay : IDisposable
{
    public enum Mode { Works, ClosesImmediately, ReturnsGarbage }

    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly Mode _mode;
    private readonly CancellationTokenSource _cts = new();

    public int Port { get; }
    public const string ExitIp = "203.0.113.7";

    public FakeSocksRelay(Mode mode)
    {
        _mode = mode;
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _ = AcceptLoop();
    }

    private async Task AcceptLoop()
    {
        while (!_cts.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await _listener.AcceptTcpClientAsync(_cts.Token); }
            catch { return; }
            _ = Handle(client);
        }
    }

    private async Task Handle(TcpClient client)
    {
        using (client)
        {
            try
            {
                var s = client.GetStream();
                if (_mode == Mode.ClosesImmediately) return;

                var buf = new byte[512];
                await ReadExactly(s, buf, 2);
                await ReadExactly(s, buf, buf[1]);
                await s.WriteAsync(new byte[] { 5, 0 });

                await ReadExactly(s, buf, 4);
                var addrLen = buf[3] switch { 1 => 4, 4 => 16, 3 => -1, _ => 0 };
                if (addrLen == -1) { await ReadExactly(s, buf, 1); addrLen = buf[0]; }
                await ReadExactly(s, buf, addrLen + 2);
                await s.WriteAsync(new byte[] { 5, 0, 0, 1, 0, 0, 0, 0, 0, 0 });

                var req = new StringBuilder();
                while (!req.ToString().Contains("\r\n\r\n"))
                {
                    var n = await s.ReadAsync(buf);
                    if (n == 0) return;
                    req.Append(Encoding.ASCII.GetString(buf, 0, n));
                }
                var body = _mode == Mode.ReturnsGarbage ? "<html>login page</html>" : ExitIp;
                var resp = $"HTTP/1.1 200 OK\r\nContent-Type: text/plain\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n{body}";
                await s.WriteAsync(Encoding.ASCII.GetBytes(resp));
            }
            catch {  }
        }
    }

    private static async Task ReadExactly(NetworkStream s, byte[] buf, int count)
    {
        var read = 0;
        while (read < count)
        {
            var n = await s.ReadAsync(buf.AsMemory(read, count - read));
            if (n == 0) throw new IOException("closed");
            read += n;
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        _listener.Stop();
    }
}

[Collection("RelayCheck statics")]
public sealed class RelayTests
{
    public RelayTests()
    {
        RelayCheck.IpCheckUrl = "http://ip-check.test/";
        RelayCheck.TrafficTimeout = TimeSpan.FromSeconds(5);
    }

    private static Proxy ProxyOn(int port) => new() { Name = "Test relay", Port = port };

    private static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }

    [Fact]
    public async Task WorkingRelay_PassesBothChecks_AndReportsExitIp()
    {
        using var relay = new FakeSocksRelay(FakeSocksRelay.Mode.Works);
        var status = await RelayCheck.CheckAsync(ProxyOn(relay.Port));

        Assert.True(status.Listening);
        Assert.Equal(FakeSocksRelay.ExitIp, status.ExitIp);
        Assert.True(status.Ok);
        Assert.Null(status.Error);
    }

    [Fact]
    public async Task NothingListening_FailsFirstCheck()
    {
        var status = await RelayCheck.CheckAsync(ProxyOn(FreePort()));

        Assert.False(status.Listening);
        Assert.False(status.Ok);
        Assert.Contains("Nothing listening", status.Error);
    }

    [Fact]
    public async Task ListeningButTrafficFails_FailsSecondCheck()
    {
        using var relay = new FakeSocksRelay(FakeSocksRelay.Mode.ClosesImmediately);
        var status = await RelayCheck.CheckAsync(ProxyOn(relay.Port));

        Assert.True(status.Listening);
        Assert.Null(status.ExitIp);
        Assert.False(status.Ok);
        Assert.Contains("Traffic", status.Error);
    }

    [Fact]
    public async Task NonIpAnswer_IsAFailure()
    {
        using var relay = new FakeSocksRelay(FakeSocksRelay.Mode.ReturnsGarbage);
        var status = await RelayCheck.CheckAsync(ProxyOn(relay.Port));

        Assert.False(status.Ok);
        Assert.Contains("isn't an IP", status.Error);
    }

    [Fact]
    public async Task CheckAll_ChecksEachProxy()
    {
        using var good = new FakeSocksRelay(FakeSocksRelay.Mode.Works);
        var a = ProxyOn(good.Port);
        var b = ProxyOn(FreePort());

        var results = await RelayCheck.CheckAllAsync(new[] { a, b });

        Assert.True(results[a.Id].Ok);
        Assert.False(results[b.Id].Ok);
    }
}

public class RelayStartInfoTests
{
    [Fact]
    public void BatFile_RunsHiddenThroughCmd()
    {
        var psi = RelayCheck.BuildRelayStartInfo(@"C:\relays\relay 1.bat");
        Assert.Equal("cmd.exe", psi.FileName);
        Assert.Equal(new[] { "/c", @"C:\relays\relay 1.bat" }, psi.ArgumentList);
        Assert.True(psi.CreateNoWindow);
        Assert.False(psi.UseShellExecute);
        Assert.Equal(@"C:\relays", psi.WorkingDirectory);
    }

    [Fact]
    public void VbsFile_RunsThroughWscriptInBatchMode()
    {
        var psi = RelayCheck.BuildRelayStartInfo(@"C:\Startup\gost-relay.vbs");
        Assert.Equal("wscript.exe", psi.FileName);
        Assert.Equal(new[] { "//B", "//Nologo", @"C:\Startup\gost-relay.vbs" }, psi.ArgumentList);
        Assert.True(psi.CreateNoWindow);
    }

    [Fact]
    public void Ps1File_RunsHiddenThroughPowerShell()
    {
        var psi = RelayCheck.BuildRelayStartInfo(@"C:\relays\r.ps1");
        Assert.Equal("powershell.exe", psi.FileName);
        Assert.Contains("Hidden", psi.ArgumentList);
        Assert.True(psi.CreateNoWindow);
    }

    [Fact]
    public void Exe_RunsDirectlyWithNoWindow()
    {
        var psi = RelayCheck.BuildRelayStartInfo(@"C:\gost\gost.exe");
        Assert.Equal(@"C:\gost\gost.exe", psi.FileName);
        Assert.True(psi.CreateNoWindow);
    }

    [Fact]
    public void MissingStartFile_ThrowsReadableError()
    {
        var ex = Assert.Throws<FileNotFoundException>(() =>
            RelayCheck.StartRelay(new Proxy { Name = "x", StartFilePath = @"C:\nope\missing.bat" }));
        Assert.Contains("missing.bat", ex.Message);
    }
}

public class ProxyLaunchArgsTests
{
    private static Account FakeAccount() => new() { DisplayName = "Alt", CharacterId = "1", SessionId = "fake-session" };

    [Fact]
    public void Proxy_AddsEachJavaSettingWithItsOwnJ()
    {
        var psi = ClientLaunch.BuildStartInfo(@"C:\RL\RuneLite.exe", FakeAccount(), "Bossing", socksPort: 10801);
        Assert.Equal(new[]
        {
            "-J", "-DsocksProxyHost=127.0.0.1",
            "-J", "-DsocksProxyPort=10801",
            "--profile=Bossing",
        }, psi.ArgumentList);
    }

    [Fact]
    public void Proxy_NeverPassesCredentialsToJava()
    {
        var psi = ClientLaunch.BuildStartInfo(@"C:\RL\RuneLite.exe", FakeAccount(), null, socksPort: 10801);
        Assert.DoesNotContain(psi.ArgumentList, a => a.Contains("Username") || a.Contains("Password") || a.Contains("user.") );
    }

    [Fact]
    public void NoProxy_HasNoJavaProxySettings()
    {
        var psi = ClientLaunch.BuildStartInfo(@"C:\RL\RuneLite.exe", FakeAccount(), null);
        Assert.DoesNotContain(psi.ArgumentList, a => a.Contains("socks"));
    }
}
