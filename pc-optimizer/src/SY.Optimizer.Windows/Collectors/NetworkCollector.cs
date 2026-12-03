using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using SY.Optimizer.Core.Models;
using SY.Optimizer.Core.Snapshot;
using SY.Optimizer.Windows.Infrastructure;
using SY.Optimizer.Windows.Native;

namespace SY.Optimizer.Windows.Collectors;

/// <summary>
/// Read-only network diagnostics. Nothing is changed. External contacts: ICMP echo to the gateway, 1.1.1.1 and 8.8.8.8, a DNS lookup and
/// Microsoft's public connectivity-test URL (the same one Windows itself uses). No user data is sent.
/// </summary>
internal static class NetworkCollector
{
    static readonly Regex VpnPattern = new(@"VPN|TAP-Windows|WireGuard|Wintun|OpenVPN|Fortinet|FortiClient|AnyConnect|Cisco|GlobalProtect|PANGP|Juniper|Pulse Secure|SonicWall|NordLynx|ProtonVPN|Windscribe|ZeroTier|Tailscale|Check Point|Hamachi",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex VirtualPattern = new(@"Hyper-V|vEthernet|VMware|VirtualBox|Loopback|WSL|Docker|Npcap|Bluetooth|Teredo|ISATAP|Kernel Debug", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static async Task CollectAsync(SystemSnapshot s, ScanContext ctx)
    {
        var n = new NetworkData();
        s.Network = n;
        var nics = NetworkInterface.GetAllNetworkInterfaces().Where(i => i.NetworkInterfaceType != NetworkInterfaceType.Loopback).ToList();
        var before = nics.ToDictionary(i => i.Id, i => Stats(i));
        var sw = Stopwatch.StartNew();
        await Task.Delay(1000, ctx.Token);
        foreach (var nic in nics)
        {
            try
            {
                var ip = nic.GetIPProperties();
                var a = new NetAdapter
                {
                    Name = nic.Name, Description = nic.Description, Type = nic.NetworkInterfaceType.ToString(), Status = nic.OperationalStatus.ToString(),
                    SpeedBps = nic.Speed > 0 ? nic.Speed : 0,
                    Mac = nic.GetPhysicalAddress() is { } mac && mac.GetAddressBytes().Length == 6 ? string.Join(":", mac.GetAddressBytes().Select(b => b.ToString("X2"))) : null,
                    IPv4 = ip.UnicastAddresses.Where(u => u.Address.AddressFamily == AddressFamily.InterNetwork).Select(u => $"{u.Address}/{u.PrefixLength}").ToList(),
                    IPv6 = ip.UnicastAddresses.Where(u => u.Address.AddressFamily == AddressFamily.InterNetworkV6 && !u.Address.IsIPv6LinkLocal).Select(u => u.Address.ToString()).ToList(),
                    Gateways = ip.GatewayAddresses.Select(g => g.Address).Where(g => !g.Equals(IPAddress.Any) && !g.Equals(IPAddress.IPv6Any)).Select(g => g.ToString()).ToList(),
                    DnsServers = ip.DnsAddresses.Where(d => !d.IsIPv6SiteLocal).Select(d => d.ToString()).ToList(),
                    IsVpn = nic.NetworkInterfaceType == NetworkInterfaceType.Ppp || VpnPattern.IsMatch(nic.Description) || VpnPattern.IsMatch(nic.Name),
                    IsVirtual = VirtualPattern.IsMatch(nic.Description) || VirtualPattern.IsMatch(nic.Name),
                };
                try { a.DhcpEnabled = ip.GetIPv4Properties()?.IsDhcpEnabled; } catch { }
                if (before.TryGetValue(nic.Id, out var b0) && Stats(nic) is var b1 && b0 is not null && b1 is not null)
                {
                    var secs = Math.Max(0.5, sw.Elapsed.TotalSeconds);
                    a.BytesSentPerSec = (long)Math.Max(0, (b1.Value.Sent - b0.Value.Sent) / secs);
                    a.BytesReceivedPerSec = (long)Math.Max(0, (b1.Value.Received - b0.Value.Received) / secs);
                }
                n.Adapters.Add(a);
            }
            catch { }
        }

        try { n.Wifi = Wlan.GetCurrentConnection(); }
        catch { s.Gap(ModuleKind.Network, "Wi-Fi", "נתוני Wi-Fi לא זמינים (שירות WLAN לא פעיל או אין מתאם אלחוטי)", "Wi-Fi data unavailable (WLAN service not running or no wireless adapter)"); }

        var gateway = n.Adapters.Where(a => a.Status == "Up" && !a.IsVirtual).SelectMany(a => a.Gateways).FirstOrDefault(g => IPAddress.TryParse(g, out var ip) && ip.AddressFamily == AddressFamily.InterNetwork);
        var count = ctx.Mode == ScanMode.Quick ? 4 : 10;
        var targets = new List<(string, string)>();
        if (gateway is not null) targets.Add((gateway, "gateway"));
        targets.Add(("1.1.1.1", "internet")); targets.Add(("8.8.8.8", "internet"));
        n.Pings = (await Task.WhenAll(targets.Select(t => PingAsync(t.Item1, t.Item2, count, ctx.Token)))).ToList();

        n.Dns = await DnsAsync("www.msftconnecttest.com", ctx.Token);
        (n.InternetReachable, n.InternetCheckDetail) = await InternetAsync(ctx.Token);
        n.Proxy = Proxy();

        if (s.Security is { } sec && sec.Connections.Count + sec.ListeningPorts.Count > 0)
            n.ProcessUsage = sec.Connections.GroupBy(c => c.Pid).Select(g => new ProcessNetUsage(g.Key, g.First().ProcessName ?? g.Key.ToString(), g.Count(), g.Count(c => c.State == "Established")))
                .OrderByDescending(p => p.ConnectionCount).Take(15).ToList();
        s.Gap(ModuleKind.Network, "Per-process bandwidth", "רוחב פס לפי תהליך אינו ניתן למדידה מדויקת ללא מעקב ETW; מוצג מספר חיבורים לכל תהליך במקום", "Per-process bandwidth cannot be measured accurately without ETW tracing; connection counts per process are shown instead");
    }

    static (long Sent, long Received)? Stats(NetworkInterface nic)
    {
        try { var st = nic.GetIPStatistics(); return (st.BytesSent, st.BytesReceived); } catch { return null; }
    }

    static async Task<PingResult> PingAsync(string target, string label, int count, CancellationToken ct)
    {
        var times = new List<long>();
        using var ping = new Ping();
        for (int i = 0; i < count; i++)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var r = await ping.SendPingAsync(IPAddress.Parse(target), TimeSpan.FromMilliseconds(1500), null, null, ct);
                if (r.Status == IPStatus.Success) times.Add(r.RoundtripTime);
            }
            catch (OperationCanceledException) { throw; }
            catch { }
            if (i < count - 1) await Task.Delay(200, ct);
        }
        double? jitter = times.Count > 1 ? times.Zip(times.Skip(1), (a, b) => Math.Abs(a - b)).Average() : null;
        return new PingResult(target, label, count, times.Count, times.Count > 0 ? Math.Round(times.Average(), 1) : null, times.Count > 0 ? times.Max() : null, jitter is null ? null : Math.Round(jitter.Value, 1));
    }

    static async Task<DnsTest> DnsAsync(string host, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(5));
            var addrs = await Dns.GetHostAddressesAsync(host, cts.Token);
            return new DnsTest(host, addrs.Length > 0, Math.Round(sw.Elapsed.TotalMilliseconds, 1), null);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return new DnsTest(host, false, null, "Timeout"); }
        catch (SocketException ex) { return new DnsTest(host, false, null, ex.SocketErrorCode.ToString()); }
    }

    static async Task<(bool?, string?)> InternetAsync(CancellationToken ct)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(6) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("Microsoft NCSI");
            var body = await http.GetStringAsync("http://www.msftconnecttest.com/connecttest.txt", ct);
            return body.Trim() == "Microsoft Connect Test" ? (true, "OK") : (false, "Unexpected response (captive portal or filtering proxy?)");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) { return (false, ex.GetType().Name); }
    }

    static ProxyInfo Proxy()
    {
        const string ie = @"Software\Microsoft\Windows\CurrentVersion\Internet Settings";
        var enabled = Env.Reg(Registry.CurrentUser, ie, "ProxyEnable") is int e && e != 0;
        var server = Env.Reg(Registry.CurrentUser, ie, "ProxyServer") as string;
        var pac = Env.Reg(Registry.CurrentUser, ie, "AutoConfigURL") as string;
        var autoDetect = Env.Reg(Registry.CurrentUser, ie + @"\Connections", "DefaultConnectionSettings") is byte[] d && d.Length > 8 && (d[8] & 0x08) != 0;
        string? winhttp = null;
        if (Env.Reg(Registry.LocalMachine, ie + @"\Connections", "WinHttpSettings") is byte[] w && w.Length >= 16)
        {
            var len = BitConverter.ToInt32(w, 12);
            if (len > 0 && 16 + len <= w.Length) winhttp = Encoding.ASCII.GetString(w, 16, len);
        }
        return new ProxyInfo(enabled, string.IsNullOrWhiteSpace(server) ? null : server, string.IsNullOrWhiteSpace(pac) ? null : pac, autoDetect, winhttp);
    }
}
