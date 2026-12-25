// 접속한 곳의 종류. 보안 규칙(열린 접속 · 다시 확인 · 기기별 허용)이 모두 이 구분을 씀.
//   Loop 이 PC · Lan 같은 네트워크 · Vpn Tailscale 등 · P2p 연결 코드 터널 · Wan 인터넷
//   인터넷(UPnP · 포트 포워딩)은 반드시 따로 연 '인터넷 문' 포트로만 받는다 → 공유기가 보낸 곳 주소를 자기 주소로 바꿔도 Lan 으로 착각하지 않음.
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace RackUp;

public enum Net { Loop, Lan, Vpn, P2p, Wan }

public static class Addr
{
    public static string Key(this Net n) => n switch { Net.Loop => "loop", Net.Lan => "lan", Net.Vpn => "vpn", Net.P2p => "p2p", _ => "wan" };
    public static IPAddress Plain(IPAddress a) => a == null ? IPAddress.None : a.IsIPv4MappedToIPv6 ? a.MapToIPv4() : a;

    public static bool InCidr(IPAddress a, string cidr)
    {
        try { a = Plain(a); if (!cidr.Contains('/')) return IPAddress.TryParse(cidr, out var one) && Plain(one).Equals(a); return IPNetwork.TryParse(cidr, out var n) && n.BaseAddress.AddressFamily == a.AddressFamily && n.Contains(a); }
        catch { return false; }
    }
    /// <summary>친 그대로의 범위(198.51.100.7/24 · 198.51.100.9)를 바른 모양(198.51.100.0/24 · 198.51.100.9/32)으로. 아니면 null</summary>
    public static string Cidr(string s)
    {
        s = (s ?? "").Trim(); int i = s.IndexOf('/'); if (!IPAddress.TryParse(i < 0 ? s : s[..i], out var a)) return null; a = Plain(a); var b = a.GetAddressBytes(); int n = b.Length * 8; if (i >= 0 && (!int.TryParse(s[(i + 1)..], out n) || n < 0 || n > b.Length * 8)) return null;
        for (int k = 0; k < b.Length * 8; k++) if (k >= n) b[k / 8] &= (byte)~(0x80 >> (k % 8)); return new IPAddress(b) + "/" + n;
    }
    static readonly string[] Priv = { "10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "169.254.0.0/16", "fc00::/7", "fe80::/10" };
    public static bool IsPrivate(IPAddress a) => Priv.Any(c => InCidr(a, c));
    public static bool IsTailscale(IPAddress a) => InCidr(a, "100.64.0.0/10") || InCidr(a, "fd7a:115c:a1e0::/48");

    /// <summary>보통 문(메인 포트)으로 들어온 연결의 종류</summary>
    public static Net Classify(IPAddress remote, IPAddress local, IEnumerable<string> vpnRanges = null)
    {
        remote = Plain(remote); local = Plain(local);
        if (IPAddress.IsLoopback(remote)) return Net.Loop;
        if (remote.Equals(local)) return Net.Loop;   // 이 PC 가 자기 LAN 주소로 접속
        if (vpnRanges != null && vpnRanges.Any(c => InCidr(remote, c))) return Net.Vpn;
        // 통신사도 100.64/10 을 쓰므로 받은 쪽 주소까지 Tailscale 일 때만
        if (IsTailscale(remote)) return IsTailscale(local) ? Net.Vpn : Net.Wan;
        if (IsPrivate(remote)) return Net.Lan;
        if (remote.AddressFamily == AddressFamily.InterNetworkV6 && local.AddressFamily == AddressFamily.InterNetworkV6
            && remote.GetAddressBytes().AsSpan(0, 8).SequenceEqual(local.GetAddressBytes().AsSpan(0, 8))) return Net.Lan;   // 같은 /64
        return Net.Wan;
    }
    /// <summary>속도 제한 · 차단에 쓰는 이름 (IPv6 은 /64 단위)</summary>
    public static string Bucket(IPAddress a)
    {
        a = Plain(a);
        if (a.AddressFamily != AddressFamily.InterNetworkV6) return a.ToString();
        var b = a.GetAddressBytes(); Array.Clear(b, 8, 8); return new IPAddress(b) + "/64";
    }

    static (long at, HashSet<string> set) _gw;
    /// <summary>기본 게이트웨이(공유기) 주소. 여기서 온 것은 바깥 연결을 대신 넘긴 것일 수 있어 '인증 없이 접속'에서 뺀다</summary>
    public static bool IsGateway(IPAddress a)
    {
        if (_gw.set == null || U.Now - _gw.at > 30)
            try { _gw = (U.Now, NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up).SelectMany(n => n.GetIPProperties().GatewayAddresses).Select(g => Plain(g.Address).ToString()).ToHashSet()); }
            catch { _gw = (U.Now, new()); }
        return _gw.set.Contains(Plain(a).ToString());
    }

    /// <summary>이 PC 의 주소들 (연결 안내용): ip · 종류 · 어댑터 이름</summary>
    public static List<Obj> Mine()
    {
        var l = new List<Obj>();
        try
        {
            foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                bool gw = n.GetIPProperties().GatewayAddresses.Any(g => !g.Address.Equals(IPAddress.Any));
                foreach (var u in n.GetIPProperties().UnicastAddresses)
                {
                    var a = u.Address; if (a.AddressFamily == AddressFamily.InterNetworkV6 && (a.IsIPv6LinkLocal || a.IsIPv6Temporary())) continue;
                    if (a.ToString().StartsWith("169.254.")) continue;
                    var kind = IsTailscale(a) ? "vpn" : IsPrivate(a) ? "lan" : "wan";
                    l.Add(new Obj("ip", a.ToString(), "v6", a.AddressFamily == AddressFamily.InterNetworkV6, "net", kind, "nic", n.Name, "main", gw));
                }
            }
        }
        catch { }
        return l.OrderBy(o => o.Bool("v6")).ThenByDescending(o => o.Bool("main")).ToList();
    }
    static bool IsIPv6Temporary(this IPAddress _) => false;
    public static string TailscaleIp() => Mine().Where(o => o.Str("net") == "vpn" && !o.Bool("v6")).Select(o => o.Str("ip")).FirstOrDefault() ?? "";
}
