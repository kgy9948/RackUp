// 네트워크 (Windows): 연결 목록(프로세스까지) · DNS · Wi-Fi · 방화벽 규칙 · 어댑터
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace RackUp.Win;

public static unsafe class WNet
{
    [DllImport("iphlpapi.dll")] static extern int GetExtendedTcpTable(void* b, ref int size, bool sort, int af, int cls, int res);
    [DllImport("iphlpapi.dll")] static extern int GetExtendedUdpTable(void* b, ref int size, bool sort, int af, int cls, int res);
    static readonly string[] St = { "", "closed", "listen", "syn-sent", "syn-recv", "established", "fin-wait-1", "fin-wait-2", "close-wait", "closing", "last-ack", "time-wait", "delete-tcb" };
    static int Port(uint p) => ((int)(p & 0xFF) << 8) | (int)((p >> 8) & 0xFF);
    static string V6(byte* p, uint scope) { var a = new IPAddress(new ReadOnlySpan<byte>(p, 16)); return a.ToString(); }

    public static List<Obj> Conns(bool names = false)
    {
        var r = new List<Obj>();
        void Table(bool tcp, int af)
        {
            int size = 0; if (tcp) GetExtendedTcpTable(null, ref size, false, af, 5, 0); else GetExtendedUdpTable(null, ref size, false, af, 1, 0); if (size == 0) return; size += 8192; var b = Marshal.AllocHGlobal(size);
            try
            {
                if ((tcp ? GetExtendedTcpTable((void*)b, ref size, false, af, 5, 0) : GetExtendedUdpTable((void*)b, ref size, false, af, 1, 0)) != 0) return; int n = *(int*)b; byte* p = (byte*)b + 4;
                for (int i = 0; i < n; i++)
                {
                    Obj o;
                    if (tcp && af == 2) { uint* q = (uint*)p; o = new Obj("proto", "tcp", "local", new IPAddress(q[1]).ToString(), "lport", Port(q[2]), "remote", q[0] == 2 ? "" : new IPAddress(q[3]).ToString(), "rport", q[0] == 2 ? 0 : Port(q[4]), "state", q[0] < St.Length ? St[q[0]] : "", "pid", (int)q[5]); p += 24; }
                    else if (tcp) { uint* q = (uint*)p; uint st = q[12]; o = new Obj("proto", "tcp6", "local", V6(p, q[4]), "lport", Port(q[5]), "remote", st == 2 ? "" : V6(p + 24, q[10]), "rport", st == 2 ? 0 : Port(q[11]), "state", st < St.Length ? St[st] : "", "pid", (int)q[13]); p += 56; }
                    else if (af == 2) { uint* q = (uint*)p; o = new Obj("proto", "udp", "local", new IPAddress(q[0]).ToString(), "lport", Port(q[1]), "remote", "", "rport", 0, "state", "", "pid", (int)q[2]); p += 12; }
                    else { uint* q = (uint*)p; o = new Obj("proto", "udp6", "local", V6(p, q[4]), "lport", Port(q[5]), "remote", "", "rport", 0, "state", "", "pid", (int)q[6]); p += 28; }
                    r.Add(o);
                }
            }
            finally { Marshal.FreeHGlobal(b); }
        }
        Table(true, 2); Table(true, 23); Table(false, 2); Table(false, 23);
        if (names) { var by = new Dictionary<int, string>(); foreach (var o in r) { int id = o.Int("pid"); if (!by.TryGetValue(id, out var nm)) { nm = id == 0 ? "" : id == 4 ? "System" : Path.GetFileName(N.ImagePath(id)); if (nm.Length == 0 && id > 4) try { using var x = System.Diagnostics.Process.GetProcessById(id); nm = x.ProcessName; } catch { } by[id] = nm; } o["name"] = nm; } }
        return r;
    }

    // ── DNS ──
    [DllImport("dnsapi.dll")] static extern bool DnsFlushResolverCache();
    public static object FlushDns() => DnsFlushResolverCache() ? new Obj("ok", true) : throw new Fail("win", "DnsFlushResolverCache");
    static NetworkInterface Nic(string id) => NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(n => n.Id == id) ?? throw new Fail("gone", L.S("그 어댑터가 없습니다.", "No such adapter."));
    static void Netsh(params string[] a) { if (!N.IsAdmin) throw new NeedAdmin(); var (c, o) = U.Run(U.Sys32("netsh.exe"), a, 30000); if (c != 0) throw new Fail("run", U.Clean(o, 200)); }
    /// <summary>servers 가 비면 자동(DHCP)으로</summary>
    public static object SetDns(string id, List<string> servers)
    {
        var n = Nic(id); var ip = servers.Select(s => IPAddress.TryParse(s, out var a) ? a : throw new Fail("args", L.S("DNS 주소가 맞지 않습니다: ", "Bad DNS address: ") + s)).ToList();
        foreach (var (fam, af) in new[] { ("ipv4", System.Net.Sockets.AddressFamily.InterNetwork), ("ipv6", System.Net.Sockets.AddressFamily.InterNetworkV6) })
        {
            var l = ip.Where(x => x.AddressFamily == af).ToList(); if (l.Count == 0) { if (ip.Count == 0) Netsh("interface", fam, "set", "dnsservers", "name=" + n.Name, "source=dhcp"); continue; }
            Netsh("interface", fam, "set", "dnsservers", "name=" + n.Name, "source=static", "address=" + l[0], "validate=no"); for (int i = 1; i < l.Count; i++) Netsh("interface", fam, "add", "dnsservers", "name=" + n.Name, "address=" + l[i], "index=" + (i + 1), "validate=no");
        }
        DnsFlushResolverCache(); return new Obj("ok", true);
    }
    /// <summary>via = 이 원격 접속이 들어온 어댑터의 주소. 그 어댑터는 끌 수 없음 (끄면 다시 켤 방법이 없음)</summary>
    public static object SetNic(string id, bool on, string via)
    {
        var n = Nic(id); if (!on && via != null && n.GetIPProperties().UnicastAddresses.Any(u => Addr.Plain(u.Address).ToString() == via)) throw new Fail("protected", L.S("지금 이 접속이 쓰는 어댑터라 끌 수 없습니다.", "This connection uses that adapter, so it cannot be turned off."));
        Netsh("interface", "set", "interface", "name=" + n.Name, on ? "admin=enabled" : "admin=disabled"); return new Obj("ok", true);
    }

    // ── Wi-Fi (wlanapi) ──
    [DllImport("wlanapi.dll")] static extern int WlanOpenHandle(uint v, IntPtr r, out uint nv, out IntPtr h);
    [DllImport("wlanapi.dll")] static extern int WlanCloseHandle(IntPtr h, IntPtr r);
    [DllImport("wlanapi.dll")] static extern int WlanEnumInterfaces(IntPtr h, IntPtr r, out IntPtr l);
    [DllImport("wlanapi.dll")] static extern int WlanGetAvailableNetworkList(IntPtr h, Guid* g, uint fl, IntPtr r, out IntPtr l);
    [DllImport("wlanapi.dll")] static extern int WlanQueryInterface(IntPtr h, Guid* g, int op, IntPtr r, out int size, out IntPtr d, IntPtr t);
    [DllImport("wlanapi.dll")] static extern int WlanScan(IntPtr h, Guid* g, IntPtr s, IntPtr d, IntPtr r);
    [DllImport("wlanapi.dll")] static extern void WlanFreeMemory(IntPtr p);
    public static Obj Wifi(bool scan)
    {
        var res = new Obj("has", false, "nets", new List<object>()); IntPtr h; try { if (WlanOpenHandle(2, 0, out _, out h) != 0) return res; } catch (DllNotFoundException) { return res; }
        try
        {
            if (WlanEnumInterfaces(h, 0, out var l) != 0) return res; int n = *(int*)l; if (n == 0) { WlanFreeMemory(l); return res; } Guid g = *(Guid*)(l + 8); res["has"] = true; res["nic"] = new string((char*)(l + 8 + 16)); WlanFreeMemory(l);
            if (scan && WlanScan(h, &g, 0, 0, 0) == 0) Thread.Sleep(3500);
            if (WlanQueryInterface(h, &g, 7, 0, out _, out var cur, 0) == 0) { byte* p = (byte*)cur; int sl = *(int*)(p + 520); if (sl is > 0 and <= 32) { res["ssid"] = Encoding.UTF8.GetString(p + 524, sl); res["signal"] = *(int*)(p + 524 + 32 + 4 + 6 + 2 + 4 + 4); } WlanFreeMemory(cur); }
            if (WlanGetAvailableNetworkList(h, &g, 0, 0, out var av) == 0)
            {
                int c = *(int*)av; var seen = new Dictionary<string, Obj>();
                for (int i = 0; i < c && i < 300; i++) { byte* p = (byte*)av + 8 + i * 628; int sl = *(int*)(p + 512); if (sl is <= 0 or > 32) continue; var s = Encoding.UTF8.GetString(p + 516, sl); int q = *(int*)(p + 604); bool sec = *(int*)(p + 608) != 0; if (!seen.TryGetValue(s, out var e) || e.Int("signal") < q) seen[s] = new Obj("ssid", s, "signal", q, "secure", sec, "saved", (*(int*)(p + 620) & 2) != 0, "now", (*(int*)(p + 620) & 1) != 0); }
                res["nets"] = seen.Values.OrderByDescending(x => x.Int("signal")).Cast<object>().ToList(); WlanFreeMemory(av);
            }
        }
        finally { WlanCloseHandle(h, 0); }
        return res;
    }

    // ── 방화벽 (읽기 = 레지스트리, 쓰기 = netsh 고정 인자). RackUp 이 만든 규칙만 지우거나 바꿈 ──
    const string Fw = @"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy";
    public static Obj Firewall()
    {
        var prof = new Obj(); foreach (var (k, id) in new[] { ("DomainProfile", "domain"), ("StandardProfile", "private"), ("PublicProfile", "public") }) { using var p = Registry.LocalMachine.OpenSubKey(Fw + @"\" + k); prof[id] = Convert.ToInt32(p?.GetValue("EnableFirewall") ?? 0) == 1; }
        var l = new List<Obj>(); using var rk = Registry.LocalMachine.OpenSubKey(Fw + @"\FirewallRules");
        foreach (var name in rk?.GetValueNames() ?? [])
        {
            var f = (rk.GetValue(name) as string ?? "").Split('|'); var d = new Dictionary<string, List<string>>(); foreach (var x in f) { int e = x.IndexOf('='); if (e > 0) { if (!d.TryGetValue(x[..e], out var v)) d[x[..e]] = v = new(); v.Add(x[(e + 1)..]); } }
            string G(string k) => d.TryGetValue(k, out var v) ? string.Join(",", v) : ""; var nm = G("Name");
            l.Add(new Obj("id", name, "name", nm.StartsWith('@') ? Indirect(nm) : nm, "on", G("Active") == "TRUE", "dir", G("Dir") == "In" ? "in" : "out", "allow", G("Action") == "Allow", "proto", G("Protocol") switch { "6" => "TCP", "17" => "UDP", "1" => "ICMP", "" => "*", var o => o }, "port", G("LPort"), "app", G("App"), "profile", G("Profile"), "mine", nm.StartsWith("RackUp")));
        }
        return new Obj("profiles", prof, "rules", l.OrderByDescending(x => x.Bool("mine")).ThenBy(x => x.Str("name"), StringComparer.CurrentCultureIgnoreCase).ToList());
    }
    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int SHLoadIndirectString(string s, char* b, int n, IntPtr r);
    static readonly Dictionary<string, string> _ind = new();
    public static string Indirect(string s) { lock (_ind) if (_ind.TryGetValue(s, out var v)) return v; var b = stackalloc char[512]; var r = SHLoadIndirectString(s, b, 512, 0) == 0 ? new string(b) : s; lock (_ind) _ind[s] = r; return r; }
    public static object FwAdd(string name, string dir, string proto, string port, bool allow, string profile)
    {
        name = U.Clean(name, 60); if (name.Length == 0 || name.Contains('"')) throw new Fail("args", L.S("이름을 넣으세요.", "Enter a name.")); if (proto is not ("TCP" or "UDP")) throw new Fail("args", "proto");
        if (!System.Text.RegularExpressions.Regex.IsMatch(port ?? "", @"^\d{1,5}(-\d{1,5})?(,\d{1,5}(-\d{1,5})?){0,15}$")) throw new Fail("args", L.S("포트는 80 이나 8000-8010 처럼 넣으세요.", "Enter ports like 80 or 8000-8010."));
        if (profile is not ("private" or "public" or "domain" or "any")) profile = "private";
        Netsh("advfirewall", "firewall", "add", "rule", "name=RackUp: " + name, "dir=" + (dir == "out" ? "out" : "in"), "action=" + (allow ? "allow" : "block"), "protocol=" + proto, "localport=" + port, "profile=" + profile); return new Obj("ok", true);
    }
    static Obj Mine(string id) { var r = (Firewall()["rules"] as List<Obj>).FirstOrDefault(x => x.Str("id") == id) ?? throw new Fail("gone", L.S("그 규칙이 없습니다.", "No such rule.")); if (!r.Bool("mine")) throw new Fail("protected", L.S("RackUp 이 만든 규칙만 바꿀 수 있습니다.", "Only rules made by RackUp can be changed here.")); return r; }
    public static object FwDel(string id) { Netsh("advfirewall", "firewall", "delete", "rule", "name=" + Mine(id).Str("name")); return new Obj("ok", true); }
    public static object FwSet(string id, bool on) { Netsh("advfirewall", "firewall", "set", "rule", "name=" + Mine(id).Str("name"), "new", "enable=" + (on ? "yes" : "no")); return new Obj("ok", true); }
    /// <summary>다른 기기가 들어올 수 있게 이 프로그램의 포트만 열기 (개인 네트워크 · Tailscale)</summary>
    public static object FwSelf(string exe, bool on, int[] ports, bool pub = false)
    {
        try { Netsh("advfirewall", "firewall", "delete", "rule", "name=RackUp"); } catch (NeedAdmin) { throw; } catch { } _fwAt = -1L << 40;
        // Windows 가 처음에 물었을 때 '취소'를 누르면 이 프로그램을 막는 규칙이 생기고, 막는 규칙이 허용보다 셈: 이 프로그램에만 걸린 것을 지우고 새로 만듦
        if (on) try { Netsh("advfirewall", "firewall", "delete", "rule", "name=all", "dir=in", "program=" + exe); } catch (NeedAdmin) { throw; } catch { }
        if (on && pub) Netsh("advfirewall", "firewall", "add", "rule", "name=RackUp", "dir=in", "action=allow", "protocol=TCP", "localport=" + ports[0], "program=" + exe, "profile=public", "remoteip=localsubnet");
        if (on) Netsh("advfirewall", "firewall", "add", "rule", "name=RackUp", "dir=in", "action=allow", "protocol=TCP", "localport=" + string.Join(",", ports), "program=" + exe, "profile=private,domain"); return new Obj("ok", true);
    }
    /// <summary>RackUp 이 만든 규칙이 하나라도 있는지 (제거할 때 치울 것이 있나)</summary>
    public static bool FwSelfAny() { try { using var rk = Registry.LocalMachine.OpenSubKey(Fw + @"\FirewallRules"); return rk?.GetValueNames().Any(n => rk.GetValue(n) is string s && s.Contains("|Name=RackUp|")) == true; } catch { return false; } }
    static long _fwAt = -1L << 40; static (string code, string net) _fw; static string _fwKey;
    /// <summary>다른 기기가 정말 이 포트에 닿을 수 있는지. 괜찮으면 null, 아니면 none 규칙 없음 · port 옛 포트의 규칙 · app 다른 자리의 RackUp 규칙 · block 막는 규칙 · public 지금 네트워크가 '공용'
    /// 규칙이 있기만 하면 괜찮다고 하던 것: 막힌 쪽 브라우저는 까닭 없이 끝없이 기다리므로 여기서 바로 말해야 함</summary>
    public static (string code, string net) FwWhy(string exe, int port)
    {
        var key = exe + port; if (key == _fwKey && Environment.TickCount64 - _fwAt < 5000) return _fw; try
        {
            List<string> rules; List<(string name, int cat)> nets; Func<int, bool> on;
            if (Environment.GetEnvironmentVariable("RACKUP_BIND") == "127.0.0.1" && Environment.GetEnvironmentVariable("RACKUP_TEST_FW") is { Length: > 0 } tf) { var o = Json.ParseObj(File.ReadAllText(tf)); rules = o.Strs("rules").Select(x => x.Replace("{exe}", exe)).ToList(); nets = o.List("nets").OfType<Obj>().Select(x => (x.Str("name"), x.Int("cat"))).ToList(); on = c => o.Strs("on").Contains(c.ToString()); }
            else
            {
                using var rk = Registry.LocalMachine.OpenSubKey(Fw + @"\FirewallRules"); rules = (rk?.GetValueNames() ?? []).Select(n => rk.GetValue(n) as string ?? "").Where(s => s.Contains("rackup", StringComparison.OrdinalIgnoreCase)).ToList(); nets = Networks();
                on = c => { using var p = Registry.LocalMachine.OpenSubKey(Fw + @"\" + (c == 0 ? "PublicProfile" : c == 2 ? "DomainProfile" : "StandardProfile")); return Convert.ToInt32(p?.GetValue("EnableFirewall") ?? 0) == 1; };
            }
            _fw = Judge(rules, exe, port, nets, on);
        }
        catch (Exception ex) { Log.Write("firewall: " + ex.Message); _fw = (null, null); } _fwKey = key; _fwAt = Environment.TickCount64; return _fw;
    }
    static (string, string) Judge(List<string> rules, string exe, int port, List<(string name, int cat)> nets, Func<int, bool> on)
    {
        var rs = rules.Select(s => s.Split('|')).Where(f => f.Contains("Active=TRUE") && f.Contains("Dir=In") && (f.Contains("Protocol=6") || !f.Any(x => x.StartsWith("Protocol=")))).ToList(); bool App_(string[] f) => f.FirstOrDefault(x => x.StartsWith("App=")) is not { } a || Environment.ExpandEnvironmentVariables(a[4..]).Equals(exe, StringComparison.OrdinalIgnoreCase); bool Port(string[] f) => !f.Any(x => x.StartsWith("LPort")) || f.Any(x => x == "LPort=" + port); bool Prof(string[] f, int c) => !f.Any(x => x.StartsWith("Profile=")) || f.Contains("Profile=" + (c == 0 ? "Public" : c == 2 ? "Domain" : "Private"));
        foreach (var (name, c) in nets.OrderByDescending(x => x.cat == 0))
        {
            if (!on(c)) continue; var here = rs.Where(f => Prof(f, c)).ToList(); if (here.Any(f => f.Contains("Action=Block") && f.Any(x => x.StartsWith("App=")) && App_(f) && Port(f))) return ("block", name); var ok = here.Where(f => f.Contains("Action=Allow")).ToList(); if (ok.Any(f => App_(f) && Port(f))) continue;
            var mine = rs.Where(f => f.Contains("Action=Allow") && f.Contains("Name=RackUp")).ToList(); if (mine.Count == 0) return ("none", name); if (!mine.Any(App_)) return ("app", name); if (!mine.Any(f => App_(f) && Port(f))) return ("port", name); return ("public", name);
        }
        return (null, null);
    }
    /// <summary>들어오는 규칙을 읽어 두고, 프로그램 · 포트마다 지금 이어진 네트워크에서 닿는지 어림함. 규칙을 바꾸지 않음</summary>
    public sealed class Walls
    {
        sealed record Rule(bool Allow, int Proto, List<(int a, int b)> Ports, HashSet<string> Prof, string App, string Svc, bool Near, bool Part); readonly List<Rule> _r = new(); List<(string name, int cat)> _n; Func<int, bool> _on, _free;
        static Rule Read(string s)
        {
            var f = s.Split('|'); if (!f.Contains("Active=TRUE") || !f.Contains("Dir=In") || f.Any(x => x.StartsWith("AppPkgId=")) && !f.Any(x => x.StartsWith("App="))) return null; string G(string k) => f.FirstOrDefault(x => x.StartsWith(k + "="))?[(k.Length + 1)..]; List<(int, int)> ports = null;
            foreach (var x in f.Where(x => x.StartsWith("LPort"))) { ports ??= new(); var v = x[(x.IndexOf('=') + 1)..]; if (v == "RPC") ports.Add((49152, 65535)); else if (v == "RPC-EPMap") ports.Add((135, 135)); else { var q = v.Split('-'); if (int.TryParse(q[0], out var a)) ports.Add((a, q.Length > 1 && int.TryParse(q[1], out var b) ? b : a)); } }
            var ra = f.Where(x => x.StartsWith("RA4=") || x.StartsWith("RA6=")).Select(x => x[4..]).ToList(); var pf = f.Where(x => x.StartsWith("Profile=")).Select(x => x[8..]).ToHashSet(); var app = G("App"); bool near = ra.Count > 0 && ra.All(x => x is "LocalSubnet" or "fe80::/64");
            return new(G("Action") != "Block", int.TryParse(G("Protocol"), out var p) ? p : -1, ports, pf.Count == 0 ? null : pf, app == null ? null : Environment.ExpandEnvironmentVariables(app), G("Svc"), near, ra.Count > 0 && !near || f.Any(x => x.StartsWith("LA4=") || x.StartsWith("LA6=") || x.StartsWith("RPort") || x.StartsWith("IF=") || x.StartsWith("IFType=") || x.StartsWith("LUAuth=") || x.StartsWith("RMauth=") || x.StartsWith("RUAuth=") || x.StartsWith("Security=")));
        }
        public static Walls Load()
        {
            var w = new Walls { _n = Networks() }; foreach (var k in new[] { Fw + @"\FirewallRules", @"SOFTWARE\Policies\Microsoft\WindowsFirewall\FirewallRules" }) { using var rk = Registry.LocalMachine.OpenSubKey(k); foreach (var n in rk?.GetValueNames() ?? []) if (rk.GetValue(n) is string s && Read(s) is { } r) w._r.Add(r); }
            static int V(int c, string name, int def) { using var p = Registry.LocalMachine.OpenSubKey(Fw + @"\" + (c == 0 ? "PublicProfile" : c == 2 ? "DomainProfile" : "StandardProfile")); return Convert.ToInt32(p?.GetValue(name) ?? def); } w._on = c => V(c, "EnableFirewall", 0) == 1; w._free = c => V(c, "DefaultInboundAction", 1) == 0; return w;
        }
        public static Walls From(Obj o) { var w = new Walls { _n = (o.List("nets") ?? new()).OfType<Obj>().Select(x => (x.Str("name"), x.Int("cat"))).ToList(), _on = c => o.Strs("on").Contains(c.ToString()), _free = _ => false }; foreach (var s in o.Strs("rules")) if (Read(s) is { } r) w._r.Add(r); return w; }
        /// <summary>off 방화벽 꺼짐 · open 닿음 · near 같은 네트워크에서만 · some 정해 둔 곳에서만 · blocked 막힘 · null 모름</summary>
        public string Reach(string exe, int port, bool tcp, List<string> svcs)
        {
            if (_n.Count == 0) return null; int best = 0; foreach (var (_, c) in _n)
            {
                if (!_on(c)) { best = 4; continue; } var pf = c == 0 ? "Public" : c == 2 ? "Domain" : "Private"; int here = _free(c) ? 3 : 0; bool stop = false; foreach (var r in _r)
                {
                    if (r.Proto != -1 && r.Proto != (tcp ? 6 : 17) || r.Prof != null && !r.Prof.Contains(pf) || r.Ports != null && !r.Ports.Any(q => port >= q.a && port <= q.b) || r.App != null && !r.App.Equals(exe ?? "", StringComparison.OrdinalIgnoreCase)) continue; bool part = r.Part;
                    if (!string.IsNullOrEmpty(r.Svc)) { if (r.Svc != "*" && svcs != null && !svcs.Contains(r.Svc, StringComparer.OrdinalIgnoreCase)) continue; if (svcs == null) part = true; } if (!r.Allow) { if (!part && !r.Near) stop = true; continue; } here = Math.Max(here, part ? 1 : r.Near ? 2 : 3);
                }
                best = Math.Max(best, stop ? 0 : here);
            }
            return best switch { 4 => "off", 3 => "open", 2 => "near", 1 => "some", _ => "blocked" };
        }
    }
    [DllImport("ole32.dll")] static extern int CoInitializeEx(IntPtr r, int f); [DllImport("ole32.dll")] static extern int CoCreateInstance(in Guid c, IntPtr o, int ctx, in Guid i, out IntPtr p);
    /// <summary>지금 이어져 있는 네트워크와 종류 (0 공용 · 1 개인 · 2 도메인)</summary>
    static List<(string name, int cat)> Networks()
    {
        var l = new List<(string, int)>(); CoInitializeEx(0, 0); if (CoCreateInstance(new Guid("dcb00c01-570f-4a9b-8d69-199fdba5723b"), 0, 23, new Guid("dcb00000-570f-4a9b-8d69-199fdba5723b"), out var m) < 0) return l; static IntPtr* V(IntPtr p) => *(IntPtr**)p; static void Free(IntPtr p) => ((delegate* unmanaged<IntPtr, uint>)V(p)[2])(p);
        try
        {
            IntPtr en; if (((delegate* unmanaged<IntPtr, int, IntPtr*, int>)V(m)[7])(m, 1, &en) < 0 || en == 0) return l;   // 1 = 이어진 것만
            try { for (int i = 0; i < 50; i++) { IntPtr n = 0; uint got = 0; if (((delegate* unmanaged<IntPtr, uint, IntPtr*, uint*, int>)V(en)[8])(en, 1, &n, &got) != 0 || got == 0 || n == 0) break; int c = 1; IntPtr s = 0; ((delegate* unmanaged<IntPtr, int*, int>)V(n)[18])(n, &c); ((delegate* unmanaged<IntPtr, IntPtr*, int>)V(n)[7])(n, &s); l.Add((s == 0 ? "" : Marshal.PtrToStringBSTR(s), c)); if (s != 0) Marshal.FreeBSTR(s); Free(n); } } finally { Free(en); }
        }
        finally { Free(m); } return l;
    }
}
