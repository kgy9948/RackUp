// 네트워크 도구 (두 OS 공통): 어댑터 · 핑 · 경로 · 이름 찾기 · 기기 깨우기 · 이웃 기기
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.RegularExpressions;

namespace RackUp;

public static class NetTools
{
    static string Mac(PhysicalAddress a) => string.Join(":", a.GetAddressBytes().Select(b => b.ToString("X2")));
    public static List<Obj> Ifaces()
    {
        var r = new List<Obj>();
        foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (n.NetworkInterfaceType == NetworkInterfaceType.Loopback || Regex.IsMatch(n.Name, @"-(WFP|QoS|Npcap|Native|Virtual WiFi|VirtualBox NDIS)") || n.Description.Contains("Filter") && n.Name.Contains('-') && n.Name.Length > 40) continue;
            try
            {
                var p = n.GetIPProperties(); var s = n.GetIPStatistics(); var dns = new List<object>(); try { dns = p.DnsAddresses.Select(a => (object)a.ToString()).Where(a => !((string)a).StartsWith("fec0:")).ToList(); } catch { }
                bool dhcp = false; try { if (App.Win) dhcp = p.GetIPv4Properties().IsDhcpEnabled; } catch { }
                r.Add(new Obj("id", n.Id, "name", n.Name, "desc", n.Description, "type", n.NetworkInterfaceType switch { NetworkInterfaceType.Wireless80211 => "wifi", NetworkInterfaceType.Tunnel or NetworkInterfaceType.Ppp => "vpn", _ => n.Description.Contains("Tailscale") || n.Name.Contains("Tailscale") || n.Description.Contains("WireGuard") || n.Description.Contains("Wintun") ? "vpn" : n.Description.Contains("Bluetooth") ? "bt" : n.Description.Contains("Virtual") || n.Description.Contains("Hyper-V") || n.Name.StartsWith("veth") || n.Name.StartsWith("docker") || n.Name.StartsWith("br-") ? "virtual" : "lan" },
                    "up", n.OperationalStatus == OperationalStatus.Up, "speed", n.OperationalStatus == OperationalStatus.Up ? n.Speed : 0, "mac", Mac(n.GetPhysicalAddress()), "ips", p.UnicastAddresses.Select(a => (object)(a.Address.ToString() + "/" + a.PrefixLength)).ToList(), "gw", p.GatewayAddresses.Select(g => (object)g.Address.ToString()).Where(g => (string)g != "0.0.0.0").ToList(), "dns", dns, "dhcp", dhcp, "rx", s.BytesReceived, "tx", s.BytesSent));
            }
            catch { }
        }
        return r.OrderByDescending(x => x.Bool("up")).ThenByDescending(x => (x["gw"] as List<object>)?.Count ?? 0).ToList();
    }
    static string Host(string h) { h = h.Trim(); if (Uri.CheckHostName(h) == UriHostNameType.Unknown) throw new Fail("args", L.S("주소가 맞지 않습니다.", "That is not a valid address.")); return h; }
    public static object Ping(string host, int n)
    {
        host = Host(host); var l = new List<object>(); using var p = new Ping(); var ok = new List<long>(); string ip = "";
        for (int i = 0; i < n; i++) { try { var r = p.Send(host, 2000); if (r.Status == IPStatus.Success) { ok.Add(r.RoundtripTime); l.Add(r.RoundtripTime); ip = r.Address.ToString(); } else l.Add(null); } catch (PingException ex) { throw new Fail("ping", ex.InnerException?.Message ?? ex.Message); } if (i < n - 1) Thread.Sleep(300); }
        return new Obj("ip", ip, "times", l, "lost", n - ok.Count, "avg", ok.Count > 0 ? ok.Average() : null, "min", ok.Count > 0 ? ok.Min() : null, "max", ok.Count > 0 ? ok.Max() : null);
    }
    public static object Trace(string host)
    {
        host = Host(host); var l = new List<object>(); using var p = new Ping(); IPAddress dst; try { dst = Dns.GetHostAddresses(host).OrderBy(a => a.AddressFamily == AddressFamily.InterNetwork ? 0 : 1).First(); } catch { throw new Fail("dns", L.S("이름을 찾지 못했습니다.", "Name not found.")); }
        for (int ttl = 1; ttl <= 24; ttl++) { var sw = System.Diagnostics.Stopwatch.StartNew(); PingReply r; try { r = p.Send(dst, 1200, new byte[32], new PingOptions(ttl, true)); } catch { break; } bool hit = r.Status is IPStatus.TtlExpired or IPStatus.Success; l.Add(new Obj("hop", ttl, "ip", hit ? r.Address?.ToString() : null, "ms", hit ? Math.Round(sw.Elapsed.TotalMilliseconds, 1) : null)); if (r.Status == IPStatus.Success) break; if (l.Count >= 5 && l.TakeLast(5).Cast<Obj>().All(x => x["ip"] == null)) break; }
        return new Obj("ip", dst.ToString(), "hops", l);
    }
    public static object Lookup(string host) { host = Host(host); var sw = System.Diagnostics.Stopwatch.StartNew(); try { if (IPAddress.TryParse(host, out var ip)) return new Obj("name", Dns.GetHostEntry(ip).HostName, "ips", new[] { host }, "ms", sw.ElapsedMilliseconds); var a = Dns.GetHostAddresses(host); return new Obj("name", host, "ips", a.Select(x => (object)x.ToString()).ToList(), "ms", sw.ElapsedMilliseconds); } catch { throw new Fail("dns", L.S("이름을 찾지 못했습니다.", "Name not found.")); } }
    public static byte[] ParseMac(string mac) { var h = Regex.Replace(mac ?? "", "[^0-9A-Fa-f]", ""); if (h.Length != 12) throw new Fail("args", L.S("MAC 주소는 A1:B2:C3:D4:E5:F6 처럼 넣으세요.", "Enter the MAC like A1:B2:C3:D4:E5:F6.")); return Convert.FromHexString(h); }
    public static byte[] Magic(byte[] mac) => Enumerable.Repeat((byte)0xFF, 6).Concat(Enumerable.Repeat(mac, 16).SelectMany(x => x)).ToArray();
    /// <summary>기기 깨우기 (Wake on LAN): 연결된 네트워크마다 방송</summary>
    public static object Wake(string mac)
    {
        var pkt = Magic(ParseMac(mac)); int n = 0;
        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces().Where(x => x.OperationalStatus == OperationalStatus.Up && x.NetworkInterfaceType != NetworkInterfaceType.Loopback)) foreach (var u in ni.GetIPProperties().UnicastAddresses.Where(u => u.Address.AddressFamily == AddressFamily.InterNetwork && u.PrefixLength is > 0 and < 31))
            try { var a = u.Address.GetAddressBytes(); uint m = u.PrefixLength == 0 ? 0 : 0xFFFFFFFF << (32 - u.PrefixLength); for (int i = 0; i < 4; i++) a[i] |= (byte)(~m >> (24 - 8 * i)); using var c = new UdpClient(new IPEndPoint(u.Address, 0)) { EnableBroadcast = true }; foreach (var port in new[] { 9, 7 }) c.Send(pkt, pkt.Length, new IPEndPoint(new IPAddress(a), port)); n++; } catch { }
        return n > 0 ? new Obj("sent", n) : throw new Fail("net", L.S("보낼 수 있는 네트워크가 없습니다.", "No network to send on."));
    }
    /// <summary>최근에 통신한 이웃 기기 (ARP 표)</summary>
    public static object Neighbours()
    {
        var l = new List<Obj>();
        if (App.Win) { var (_, o) = U.Run(U.Sys32("arp.exe"), new[] { "-a" }); foreach (Match m in Regex.Matches(o, @"(\d+\.\d+\.\d+\.\d+)\s+([0-9a-f]{2}(?:-[0-9a-f]{2}){5})", RegexOptions.IgnoreCase)) { var mac = m.Groups[2].Value.Replace('-', ':').ToUpperInvariant(); if (mac.StartsWith("01:00:5E") || mac == "FF:FF:FF:FF:FF:FF") continue; l.Add(new Obj("ip", m.Groups[1].Value, "mac", mac)); } }
        else foreach (var line in File.ReadLines("/proc/net/arp").Skip(1)) { var f = line.Split(' ', StringSplitOptions.RemoveEmptyEntries); if (f.Length > 3 && f[3] != "00:00:00:00:00:00") l.Add(new Obj("ip", f[0], "mac", f[3].ToUpperInvariant())); }
        return l.DistinctBy(x => x.Str("mac")).OrderBy(x => Version.TryParse(x.Str("ip"), out var v) ? v : new Version()).ToList();
    }
}
