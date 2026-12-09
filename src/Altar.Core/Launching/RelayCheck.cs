using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Altar.Core.Model;

namespace Altar.Core.Launching;

public sealed record RelayStatus(bool Listening, string? ExitIp, string? Error, DateTime CheckedAt)
{
    public bool Ok => Listening && ExitIp is not null;
}

public static class RelayCheck
{
    public static string IpCheckUrl { get; set; } = "https://api.ipify.org";

    public static TimeSpan ListenTimeout { get; set; } = TimeSpan.FromSeconds(1);
    public static TimeSpan TrafficTimeout { get; set; } = TimeSpan.FromSeconds(10);

    public static async Task<RelayStatus> CheckAsync(Proxy proxy, CancellationToken ct = default)
    {
        if (!await IsListeningAsync(proxy.Port, ct))
            return Fail(proxy, listening: false, $"Nothing listening on 127.0.0.1:{proxy.Port}");

        try
        {
            using var handler = new SocketsHttpHandler
            {
                Proxy = new WebProxy($"socks5://127.0.0.1:{proxy.Port}"),
                UseProxy = true,
            };
            using var http = new HttpClient(handler) { Timeout = TrafficTimeout };
            var body = (await http.GetStringAsync(IpCheckUrl, ct)).Trim();
            if (!IPAddress.TryParse(body, out _))
                return Fail(proxy, listening: true, "IP check returned something that isn't an IP address");
            return new RelayStatus(true, body, null, DateTime.Now);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            var reason = ex is TaskCanceledException ? "timed out" : (ex.InnerException ?? ex).Message;
            return Fail(proxy, listening: true, $"Traffic doesn't get through: {reason}");
        }
    }

    public static async Task<bool> IsListeningAsync(int port, CancellationToken ct = default)
    {
        using var client = new TcpClient();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(ListenTimeout);
        try
        {
            await client.ConnectAsync(IPAddress.Loopback, port, timeout.Token);
            return true;
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            return false;
        }
    }

    public static async Task<Dictionary<Guid, RelayStatus>> CheckAllAsync(IEnumerable<Proxy> proxies, CancellationToken ct = default)
    {
        var list = proxies.ToList();
        var results = await Task.WhenAll(list.Select(p => CheckAsync(p, ct)));
        return list.Zip(results).ToDictionary(x => x.First.Id, x => x.Second);
    }

    public static void StartRelay(Proxy proxy)
    {
        if (!File.Exists(proxy.StartFilePath))
            throw new FileNotFoundException($"Start file not found: {proxy.StartFilePath}");

        var psi = BuildRelayStartInfo(proxy.StartFilePath);
        Process.Start(psi)?.Dispose();
        AltarLog.Info($"Started relay for proxy '{proxy.Name}' from {proxy.StartFilePath}");
    }

    public static ProcessStartInfo BuildRelayStartInfo(string startFile)
    {
        var ext = Path.GetExtension(startFile).ToLowerInvariant();
        var psi = ext switch
        {
            ".bat" or ".cmd" => new ProcessStartInfo("cmd.exe") { ArgumentList = { "/c", startFile } },
            ".vbs" or ".js" => new ProcessStartInfo("wscript.exe") { ArgumentList = { "//B", "//Nologo", startFile } },
            ".ps1" => new ProcessStartInfo("powershell.exe")
            {
                ArgumentList = { "-NoProfile", "-ExecutionPolicy", "Bypass", "-WindowStyle", "Hidden", "-File", startFile },
            },
            _ => new ProcessStartInfo(startFile),
        };
        psi.UseShellExecute = false;
        psi.CreateNoWindow = true;
        psi.WindowStyle = ProcessWindowStyle.Hidden;
        psi.WorkingDirectory = Path.GetDirectoryName(startFile) ?? "";
        return psi;
    }

    private static RelayStatus Fail(Proxy proxy, bool listening, string error)
    {
        AltarLog.Error($"Relay check failed for proxy '{proxy.Name}' (port {proxy.Port}): {error}");
        return new RelayStatus(listening, null, error, DateTime.Now);
    }
}
