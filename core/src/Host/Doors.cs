// 열린 문: 이 PC 에서 연결을 기다리는 프로그램과 포트, 누가 닿을 수 있는지(이 PC 만 · 같은 네트워크 · VPN), 방화벽이 막는지, 전에 없던 것인지.
//  방화벽 판정은 Windows 방화벽의 규칙을 읽어 어림한 것. 다른 회사의 방화벽과 공유기는 알 수 없음. 아무것도 바꾸지 않음.
//  '새 문 알림'은 처음에는 꺼짐. 켜면 2분마다 보고, 두 번 이어 보인 새 문만 알림.
using System.Net;

namespace RackUp;

public sealed class Doors(Host h) : IDisposable
{
    static readonly string Fake = Environment.GetEnvironmentVariable("RACKUP_BIND") == "127.0.0.1" ? Environment.GetEnvironmentVariable("RACKUP_TEST_DOORS") : null; static int Every => Fake != null ? 500 : 120000;
    sealed class Seen { public long First, Last; public bool Ok; } readonly Dictionary<string, Seen> _seen = new(StringComparer.Ordinal); List<Obj> _past = new(); bool _known, _dirty; readonly object _lk = new(), _scan = new(); Timer _t; readonly HashSet<string> _once = new();
    string P => Path.Combine(App.DataDir, "doors.json"); public bool Watching => h.Cfg.Care.Bool("doors");
    public void Start()
    {
        if (Demo.On) { _known = true; foreach (var k in new[] { "tcp|47600|rackup", "tcp|445|system", "tcp|5432|postgres", "udp|41641|tailscaled" }) _seen[k] = new() { First = U.Now - 40 * 86400, Last = U.Now, Ok = true }; _past.Add(new Obj("t", U.Now - 5400, "text", L.S("새로 열린 문: jellyfin.exe · 8096 (TCP)", "New open door: jellyfin.exe · 8096 (TCP)"))); return; }
        Store.Read(P, t => { var o = Json.ParseObj(t); lock (_lk) { _seen.Clear(); _past = (o.List("past") ?? new()).OfType<Obj>().ToList(); foreach (var kv in o.Sub("seen") ?? new()) if (kv.Value is Obj x) _seen[kv.Key] = new() { First = x.Long("f"), Last = x.Long("l"), Ok = x.Bool("ok") }; _known = o.Bool("known"); } }); Sync();
    }
    void Sync() { _t?.Dispose(); _t = Watching && !Demo.On ? new Timer(_ => { try { Look(); } catch (Exception ex) { Log.Write("doors: " + ex.Message); } }, null, Every, Every) : null; }
    public void Dispose() { _t?.Dispose(); if (_dirty) Save(); }
    void Save() { if (Demo.On) return; try { string t; lock (_lk) { _dirty = false; var s = new Obj(); foreach (var (k, v) in _seen) s[k] = new Obj("f", v.First, "l", v.Last, "ok", v.Ok); t = Json.Write(new Obj("v", 1, "known", _known, "seen", s, "past", _past)); } Store.Write(P, t); } catch (Exception ex) { Log.Write("doors: " + ex.Message); } }
    public List<Obj> Past() { lock (_lk) return _past.ToList(); }

    // ── 포트마다 흔한 쓰임. care = 조심할 까닭 ──
    static readonly Dictionary<string, (string ko, string en, string cko, string cen)> Uses = new()
    {
        ["21"] = ("FTP 파일 서버", "FTP file server", "암호가 그대로 오갑니다.", "Passwords travel unprotected."), ["22"] = ("SSH 원격 명령", "SSH remote shell", null, null), ["23"] = ("텔넷", "Telnet", "암호와 내용이 그대로 오갑니다. SSH 를 쓰세요.", "Everything travels unprotected. Use SSH."), ["25"] = ("메일 보내기", "Mail (SMTP)", null, null), ["53"] = ("이름 찾기 (DNS)", "Name service (DNS)", null, null), ["80"] = ("웹", "Web", null, null), ["443"] = ("웹 (HTTPS)", "Web (HTTPS)", null, null),
        ["135"] = ("Windows RPC", "Windows RPC", null, null), ["139"] = ("Windows 파일 공유 (옛 방식)", "Windows file sharing (old)", null, null), ["445"] = ("Windows 파일 공유", "Windows file sharing", null, null), ["1433"] = ("SQL Server", "SQL Server", null, null), ["3306"] = ("MySQL · MariaDB", "MySQL, MariaDB", null, null), ["3389"] = ("원격 데스크톱", "Remote Desktop", "암호가 약하면 위험합니다. 인터넷에는 열지 마세요.", "Risky with a weak password. Never open it to the internet."),
        ["5432"] = ("PostgreSQL", "PostgreSQL", null, null), ["5900"] = ("VNC 화면 나누기", "VNC screen sharing", "암호 방식이 약한 것이 많습니다.", "Many servers use weak passwords."), ["5985"] = ("Windows 원격 관리", "Windows Remote Management", null, null), ["6379"] = ("Redis", "Redis", "처음 설정에는 암호가 없습니다.", "Has no password by default."), ["9200"] = ("Elasticsearch", "Elasticsearch", "암호 없이 쓰는 일이 많습니다.", "Often runs without a password."), ["27017"] = ("MongoDB", "MongoDB", "암호 없이 쓰는 일이 많습니다.", "Often runs without a password."), ["2375"] = ("Docker 관리", "Docker control", "닿는 사람은 누구나 이 PC 를 마음대로 할 수 있습니다.", "Anyone who can reach it controls this PC."), ["11434"] = ("Ollama", "Ollama", "암호가 없습니다.", "Has no password."),
        ["1900"] = ("기기 찾기 (SSDP)", "Device discovery (SSDP)", null, null), ["5353"] = ("기기 찾기 (mDNS)", "Device discovery (mDNS)", null, null), ["5355"] = ("이름 찾기 (LLMNR)", "Name lookup (LLMNR)", null, null), ["5357"] = ("기기 찾기 (WSD)", "Device discovery (WSD)", null, null), ["137"] = ("이름 찾기 (NetBIOS)", "Name lookup (NetBIOS)", null, null), ["138"] = ("이름 찾기 (NetBIOS)", "Name lookup (NetBIOS)", null, null), ["8096"] = ("Jellyfin", "Jellyfin", null, null), ["8123"] = ("Home Assistant", "Home Assistant", null, null), ["32400"] = ("Plex", "Plex", null, null), ["25565"] = ("마인크래프트 서버", "Minecraft server", null, null), ["41641"] = ("Tailscale", "Tailscale", null, null), ["47989"] = ("게임 스트리밍", "Game streaming", null, null), ["8080"] = ("웹 (시험용으로 흔함)", "Web (common for testing)", null, null)
    };

    static string Bare(string n) { n = n.ToLowerInvariant(); return n.EndsWith(".exe") ? n[..^4] : n; }
    /// <summary>열쇠가 같은 것(종류 · 포트 · 프로그램)끼리 묶은 지금의 문</summary>
    List<Obj> Scan()
    {
        List<Obj> cs; Obj fk = null; if (Fake != null) { fk = Json.ParseObj(File.ReadAllText(Fake)); cs = (fk.List("conns") ?? new()).OfType<Obj>().ToList(); } else cs = Demo.On ? ((IEnumerable<object>)Demo.Run(Ops.All["net.conns"], new Ctx { H = h, Local = true }, new())).OfType<Obj>().ToList() : App.Win ? Win.WNet.Conns(true) : Lin.LNet.Conns(true);
        var by = new Dictionary<string, Obj>(); var vpn = h.Cfg.VpnRanges; foreach (var x in cs)
        {
            bool udp = x.Str("proto", "").StartsWith("udp"); int port = x.Int("lport"); if (!udp && x.Str("state") != "listen" || port <= 0) continue; var ip = Addr.Plain(IPAddress.TryParse(x.Str("local"), out var a) ? a : IPAddress.Any); int reach = IPAddress.IsLoopback(ip) ? 0 : ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any) ? 3 : Addr.IsTailscale(ip) || vpn.Any(c => Addr.InCidr(ip, c)) ? 1 : 2; if (udp && (reach == 0 || port >= 49152 || x.Str("remote", "").Length > 0)) continue;   // 잠깐 쓰는 UDP 포트는 문이 아님
            var n = x.Str("name", ""); bool dyn = !udp && port >= 49152 && App.Win && Bare(n) is "svchost" or "lsass" or "services" or "wininit" or "spoolsv" or "system"; var key = dyn ? "tcp|rpc|windows" : (udp ? "udp|" : "tcp|") + port + "|" + Bare(n);
            if (by.TryGetValue(key, out var o)) { o["reach"] = Math.Max(o.Int("reach"), reach); if (dyn && !((List<object>)o["ports"]).Contains(port)) ((List<object>)o["ports"]).Add(port); continue; }
            by[key] = o = new Obj("id", key, "proto", udp ? "udp" : "tcp", "port", port, "name", dyn ? "Windows" : n, "pid", x.Int("pid"), "reach", reach, "path", x.Str("path")); if (dyn) o["ports"] = new List<object> { port };
        }
        Win.WNet.Walls w = null; string wall = null; if (fk != null) w = Win.WNet.Walls.From(fk); else if (App.Win && !Demo.On) try { w = Win.WNet.Walls.Load(); } catch (Exception ex) { Log.Write("doors fw: " + ex.Message); } else if (!App.Win) { try { var p = Lin.LNet.Firewall().Sub("profiles"); wall = p.Any(k => k.Value is true) ? null : "none"; } catch { } }
        Dictionary<int, List<string>> sv = null; if (w != null && fk == null) try { sv = Win.WServices.List(false).Where(s => s.Int("pid") > 4).GroupBy(s => s.Int("pid")).ToDictionary(g => g.Key, g => g.Select(s => s.Str("name")).ToList()); } catch { }
        foreach (var o in by.Values)
        {
            var use = o.Has("ports") ? (ko: "Windows 가 스스로 여는 통로", en: "Opened by Windows itself", cko: (string)null, cen: (string)null) : Uses.GetValueOrDefault(o["port"].ToString()); int pid = o.Int("pid"), port = o.Int("port"); if (port == h.Cfg.Port || port == h.Cfg.WanPort && h.Cfg.Wan || Bare(o.Str("name")) is "rackup-core" or "rackup") use = ("RackUp 접속", "RackUp access", null, null); o["what"] = use.ko == null ? null : L.S(use.ko, use.en); if (sv?.GetValueOrDefault(pid) is { Count: > 0 } sn && Bare(o.Str("name")) == "svchost") o["svc"] = string.Join(", ", sn.Take(3));
            if (o.Int("reach") > 0) { o["wall"] = Demo.On ? port switch { 47600 or 8096 => "open", 445 => "near", _ => "open" } : w != null ? w.Reach(pid == 4 ? "System" : o.Str("path") ?? Win.N.ImagePath(pid), port, o.Str("proto") == "tcp", sv?.GetValueOrDefault(pid)) : wall; if (use.cko != null && o.Str("wall") != "blocked") o["care"] = L.S(use.cko, use.cen); } o.Remove("path");
        }
        return by.Values.OrderByDescending(x => x.Int("reach") > 0 && x.Str("wall") != "blocked").ThenBy(x => x.Str("name"), StringComparer.OrdinalIgnoreCase).ThenBy(x => x.Int("port")).ToList();
    }
    /// <summary>처음 보는 문을 적어 둠. 맨 처음 본 것들은 모두 아는 것으로 침</summary>
    List<Obj> Mark(List<Obj> l, bool all)
    {
        long now = U.Now; var fresh = new List<Obj>(); lock (_lk)
        {
            bool first = !_known; foreach (var x in l)
            {
                var k = x.Str("id"); if (!_seen.TryGetValue(k, out var s)) { if (!first && !all && x.Int("reach") > 0 && _once.Add(k)) { x["new"] = true; x["first"] = now; continue; } _once.Remove(k); _seen[k] = s = new() { First = now, Ok = first || x.Int("reach") == 0 }; _dirty = true; if (!s.Ok) fresh.Add(x); }
                if (now - s.Last > 3600) { s.Last = now; _dirty = true; } x["first"] = s.First; if (!s.Ok) x["new"] = true;
            }
            _once.IntersectWith(l.Select(x => x.Str("id"))); _known = true; if (_seen.Count > 2000) foreach (var k in _seen.OrderBy(x => x.Value.Last).Take(500).Select(x => x.Key).ToList()) _seen.Remove(k);
            foreach (var x in Demo.On ? new() : fresh) { _past.Add(new Obj("t", now, "text", L.S($"새로 열린 문: {x.Str("name")} · {x["port"]} ({x.Str("proto").ToUpperInvariant()})", $"New open door: {x.Str("name")} · {x["port"]} ({x.Str("proto").ToUpperInvariant()})"))); if (_past.Count > 200) _past.RemoveRange(0, 50); }
        }
        if (_dirty && !Demo.On) Save(); return fresh;
    }
    void Look()
    {
        if (!h.Cfg.IsOn("network") || !Monitor.TryEnter(_scan)) return; try
        {
            foreach (var g in Mark(Scan(), false).Where(x => x.Str("proto") == "tcp" && x.Str("wall") != "blocked").GroupBy(x => x.Str("name"))) { var x = g.First(); h.Alerts?.Now("door:" + x.Str("id") + ":" + U.Now, "warn", L.S($"새 문이 열렸습니다: {g.Key} · {string.Join(", ", g.Select(y => y["port"]))} 포트", $"A new door is open: {g.Key}, port {string.Join(", ", g.Select(y => y["port"]))}"), ReachText(x) + " " + L.S("직접 켠 것이 맞는지 보세요.", "Check that you meant to start it."), "network/doors"); }
        }
        finally { Monitor.Exit(_scan); }
    }
    static string ReachText(Obj x) => x.Int("reach") switch { 0 => L.S("이 PC 안에서만 닿습니다.", "Only this PC can reach it."), 1 => L.S("VPN 으로 이어진 기기가 닿을 수 있습니다.", "Devices on the VPN can reach it."), _ => x.Str("wall") == "blocked" ? L.S("방화벽이 막고 있어 다른 기기는 닿지 못합니다.", "The firewall blocks it, so other devices cannot reach it.") : x.Str("wall") == "some" ? L.S("정해 둔 몇몇 기기만 닿을 수 있습니다.", "Only certain devices can reach it.") : L.S("같은 네트워크의 다른 기기가 닿을 수 있습니다.", "Other devices on the same network can reach it.") };

    public object List(Ctx c)
    {
        List<Obj> l; lock (_scan) { l = Scan(); Mark(l, true); } foreach (var x in l) { x["say"] = ReachText(x); if (c.Role < Role.Operate) { x.Remove("pid"); x.Remove("svc"); } } int open = l.Count(x => x.Int("reach") > 0 && x.Str("wall") != "blocked");
        return new Obj("items", l, "open", open, "new", l.Count(x => x.Bool("new")), "watch", Watching, "fw", App.Win || Demo.On, "past", Past().TakeLast(20).Reverse().Cast<object>().ToList(), "port", h.Cfg.Port);
    }
    public object Ok(Obj a) { var ids = a.Strs("ids"); int n = 0; lock (_lk) { foreach (var (k, s) in _seen) if (!s.Ok && (a.Bool("all") || ids.Contains(k))) { s.Ok = true; n++; } _dirty |= n > 0; } Save(); h.Fire("care", new Obj("doors", true)); return new Obj("ok", true, "n", n); }
    public object Watch(Obj a) { bool on = a.Bool("on"); if (on && !_known) lock (_scan) Mark(Scan(), true); h.Care.Set("doors", on); Sync(); return new Obj("ok", true, "watch", on); }
}
