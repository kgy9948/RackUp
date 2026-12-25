// 호스트 하나: 설정 · 인증 · 웹 · 수집 · 알림 · 도우미를 묶음
namespace RackUp;

public sealed class Host
{
    public static Host Current; public Config Cfg; public Audit Audit; public Auth Auth; public Web Web; public Collector Col; public History Hist; public Alerts Alerts; public Files Files; public Jobs Jobs = new(); public PowerPlan Power; public Helper Helper; public LocalPipe Pipe; public Remote Remote; public PowerLog PLog; public Peers Peers; public NowApps Now; public Rules Rules; public MemAuto Mem; public Progs Progs; public Care Care; public Fleet Fleet;
    public event Action<string, Obj> Event; readonly ManualResetEventSlim _quit = new(); public void Fire(string ev, Obj o) { try { Event?.Invoke(ev, o); } catch { } Pipe?.Broadcast(ev, o); }

    /// <summary>명령줄 · 일꾼용: 웹 없이 기능만</summary>
    public static Host Light() { var h = new Host { Cfg = new Config() }; h.Files = new(h.Cfg); h.Helper = new(h); h.Power = new(h); h.Col = new(h); h.Now = new(h); h.Mem = new(h); h.Progs = new(h); return h; }
    public static Host Full()
    {
        var h = new Host { Cfg = Config.Load() }; h.Audit = new(Path.Combine(App.DataDir, "audit.jsonl")); h.Auth = new(h.Cfg, h.Audit); h.Files = new(h.Cfg); h.Helper = new(h); h.Power = new(h); h.Hist = new(Path.Combine(App.DataDir, "history.bin")); h.Alerts = new(h); h.Col = new(h); h.Web = new(h); h.Remote = new(h); h.PLog = new(h); h.Peers = new(h); h.Now = new(h); h.Mem = new(h); h.Progs = new(h); h.Rules = new(h); h.Care = new(h); h.Fleet = new(h); h.Pipe = new(h);
        h.Auth.Event += (k, o) => { h.Fire(k, o); if (k == "login" && o.Str("via") is "pin" or "password") h.Alerts.NewDevice(o); }; h.Alerts.Raised += o => h.Fire("alert", o); h.Power.Changed += () => h.Fire("power", h.Power.State()); h.Helper.Changed += () => h.Fire("helper", new Obj("on", h.Helper.Ready)); return h;
    }
    public void Start()
    {
        Current = this; Pipe.Start(); if (App.Split) Helper.AttachService(); if (Demo.On) Demo.Seed(this); PLog.Start(); Win.WService.Ending = () => PLog.Ending("pc"); Web.Start(); Col.Start(); Remote.Sync(); Peers.Start(); Now.Start(); Mem.Start(); Progs.Start(); Rules.Start(); Care.Start(); Audit.Add(L.S("RackUp", "RackUp"), "", "", "host.start", App.Version + (App.AsService ? " · service" : ""), true);
    }
    public void Quit() => _quit.Set();
    public void Wait(CancellationToken ct) { try { _quit.Wait(ct); } catch (OperationCanceledException) { } }
    public void Stop() { try { PLog.Ending("app", 250); PLog.Dispose(); Care.Dispose(); Rules.Dispose(); Mem.Dispose(); Progs.Dispose(); Peers.Stop(); Now.Dispose(); } catch { } try { Remote.Stop(); } catch { } Web.Stop(); Col.Dispose(); Hist?.Dispose(); Helper.Stop(); Pipe.Stop(); if (Current == this) Current = null; }
    /// <summary>연결 설정이 바뀌면 문 · UPnP · P2P 를 다시</summary>
    public void Rebind() => _ = Task.Run(async () => { await Task.Delay(300); Web.Start(); Remote.Sync(); Fire("host", new Obj("changed", true)); });
}

/// <summary>호스트 자신을 다루는 일: 연결 · 기기 · 세션 · PIN · 계정 · 모듈 · 백업 · 서비스</summary>
public static class HostOps
{
    public delegate Op AddOp(string name, string module, Role role, Func<Ctx, Obj, object> run, bool danger = false, bool elevate = false, bool prefer = false, bool local = false, bool files = false, bool quiet = false);
    static object Ok => new Obj("ok", true);
    /// <summary>PC 앞에서만 바꿀 수 있는 설정: 문을 여는 것 · 인증을 약하게 하는 것</summary>
    static readonly HashSet<string> LocalKeys = new() { "remote", "lan", "vpn", "wan", "upnp", "p2p", "port", "wanPort", "upnpPort", "openNets", "openCidrs", "openRole", "vpnRanges", "extraHosts", "confirmNear", "confirmFar", "askNew", "roots", "watch" };
    static readonly string[] Keys = { "remote", "lan", "vpn", "wan", "upnp", "p2p", "port", "wanPort", "upnpPort", "hostName", "extraHosts", "vpnRanges", "openNets", "openCidrs", "openRole", "pinMinutes", "idleMinutes", "sessionHours", "confirmNear", "confirmFar", "askNew", "hideName", "roots", "protect", "watch", "labs" };

    public static void Register(AddOp add)
    {
        const Role V = Role.View, A = Role.Admin;
        add("host.state", "host", V, (c, a) => State(c));
        add("host.set", "host", A, (c, a) =>
        {
            var o = new Obj(); foreach (var k in Keys) if (a.Has(k)) { if (LocalKeys.Contains(k) && !Near(c)) throw new Fail("local_only", L.S("연결과 인증 방식은 그 PC 앞에서만 바꿀 수 있습니다.", "Connection and sign-in rules can only be changed at the PC itself.")); o[k] = a[k]; }
            var before = c.H.Cfg.ToObj(); if (a.Bool("wan") || a.Bool("upnp")) { if (c.H.Cfg.Accounts.Count == 0 && c.H.Cfg.Devices.Count == 0 && !a.Bool("sure")) throw new Fail("sure", L.S("인터넷에 열기 전에 암호 계정을 만들거나 기기를 먼저 연결해 두세요.", "Before opening to the internet, add an account or pair a device.")); }
            if (a.Bool("upnp")) o["wan"] = true; if (a.Has("wan") && !a.Bool("wan")) o["upnp"] = false; if (a.Bool("p2p") && c.H.Cfg.P2pCode.Length == 0) c.H.Cfg.P2pCode = P2p.Code.New(); c.H.Cfg.Apply(o); c.H.Cfg.Save(); var after = c.H.Cfg.ToObj(); if (new[] { "remote", "lan", "vpn", "wan", "upnp", "p2p", "port", "wanPort", "upnpPort" }.Any(k => !Equals(before[k]?.ToString(), after[k]?.ToString()))) c.H.Rebind(); c.H.Fire("host", new Obj("changed", true)); return State(c);
        });
        add("host.module", "host", A, (c, a) => { var id = a.Str("id"); bool on = a.Bool("on"); if (!Modules.All.Any(m => m.Id == id)) throw new Fail("args", "id"); if (on && !c.H.Cfg.IsOn(id) && !Near(c)) throw new Fail("local_only", L.S("꺼 둔 기능은 그 PC 앞에서만 다시 켤 수 있습니다.", "A feature that was turned off can only be turned on at the PC itself.")); if (id is "system" && !on) throw new Fail("args", L.S("'한눈에'는 끌 수 없습니다.", "Overview cannot be turned off.")); if (on) c.H.Cfg.Off.Remove(id); else c.H.Cfg.Off.Add(id); c.H.Cfg.Save(); c.H.Fire("host", new Obj("changed", true)); return Ok; });
        add("host.ui", "host", V, (c, a) => { var k = "web." + (c.S?.DeviceId ?? c.S?.Account ?? "local"); if (a.Sub("set") is { } s) { if (s.ToString().Length > 8000 || c.H.Cfg.Ui.ToString().Length > 150_000 && !c.H.Cfg.Ui.Has(k)) throw new Fail("args", "size"); c.H.Cfg.Ui[k] = s; c.H.Cfg.Save(); } return c.H.Cfg.Ui[k] ?? new Obj(); }, quiet: true);
        // ── 연결 요청 · PIN ──
        add("pair.list", "host", A, (c, a) => c.H.Auth.Pending(), quiet: true);
        add("pair.allow", "host", A, (c, a) => { var g = Grant.From(a); Limit(c, g); return new Obj("pin", c.H.Auth.Approve(a.Str("id"), g), "minutes", c.H.Cfg.PinMinutes); }, danger: true);
        add("pair.deny", "host", A, (c, a) => { c.H.Auth.Deny(a.Str("id")); return Ok; });
        add("pin.new", "host", A, (c, a) => { var g = Grant.From(a); Limit(c, g); var (p, u) = c.H.Auth.MakePin(g, a.Int("minutes"), a.Bool("reuse")); return new Obj("pin", p, "until", u, "urls", Urls(c.H), "fp", c.H.Web?.Fingerprint, "link", Link(c.H, p)); }, danger: true);
        add("pin.get", "host", A, (c, a) => c.H.Auth.PinInfo(), local: true, quiet: true); add("pin.drop", "host", A, (c, a) => { c.H.Auth.DropPin(); return Ok; });
        add("host.ticket", "host", A, (c, a) => { c.H.Web.WaitReady(20000); return new Obj("ticket", c.H.Auth.Ticket(new Grant { Role = A, Term = true, Files = true, Apps = true, Auto = true, Progs = true }), "port", c.H.Cfg.Port, "fp", c.H.Web.Fingerprint, "url", $"https://127.0.0.1:{c.H.Cfg.Port}/"); }, local: true, quiet: true);
        add("host.qr", "host", A, (c, a) => Qr.Make(U.Cut(a.Str("text", ""), 900)) is { } m ? Qr.Rows(m) : throw new Fail("args", "text"), quiet: true);
        // 아무 일도 하지 않음: 터미널을 열기 전에 암호 다시 묻기만
        add("host.proof", "host", A, (c, a) => Ok, danger: true, quiet: true);
        // ── 기기 · 세션 · 계정 ──
        add("dev.list", "host", A, (c, a) => new Obj("devices", c.H.Cfg.Devices.Select(d => { var o = d.ToObj(false); o["me"] = d.Id == c.S?.DeviceId; return o; }).ToList(), "sessions", c.H.Auth.Sessions().Select(s => { var o = s.ToObj(); o["me"] = s.Id == c.S?.Id; return o; }).ToList(), "locks", c.H.Auth.Locks.List()), quiet: true);
        add("dev.set", "host", A, (c, a) =>
        {
            var d = c.H.Cfg.Devices.FirstOrDefault(x => x.Id == a.Str("id")) ?? throw new Fail("gone", L.S("그 기기가 없습니다.", "No such device.")); if (a.Str("name") is { } n && U.Clean(n, 40).Length > 0) d.Name = U.Clean(n, 40); if (a.Has("role")) d.Role = Roles.Parse(a.Str("role"), d.Role); if (a.Has("term")) { if (a.Bool("term") && !Near(c)) throw new Fail("local_only", L.S("터미널 권한은 그 PC 앞에서만 줄 수 있습니다.", "Terminal permission can only be given at the PC itself.")); d.Term = a.Bool("term"); } if (a.Has("files")) d.Files = a.Bool("files"); if (a.Has("apps")) { AppsNear(c, a); d.Apps = a.Bool("apps"); } if (a.Has("auto")) { AutoNear(c, a); d.Auto = a.Bool("auto"); } if (a.Has("progs")) { ProgsNear(c, a); d.Progs = a.Bool("progs"); } if (a.Has("nets")) d.Nets = a.Strs("nets").Where(x => x is "loop" or "lan" or "vpn" or "p2p" or "wan").ToList();
            if (a.Str("trust") is "always" or "multi") { d.Trust = a.Str("trust"); d.Left = d.Trust == "multi" && a.Int("uses") > 0 ? Math.Min(1000, a.Int("uses")) : -1; d.Until = d.Trust == "multi" && a.Int("days") > 0 ? U.Now + Math.Min(3650, a.Int("days")) * 86400L : 0; } c.H.Cfg.Save(); if (a.Has("role") || a.Has("term") || a.Has("files") || a.Has("apps") || a.Has("auto") || a.Has("progs") || a.Has("nets")) c.H.Auth.DropDeviceSessions(d.Id); return Ok;
        }, danger: true);
        add("dev.del", "host", A, (c, a) => { if (!c.H.Auth.RemoveDevice(a.Str("id"))) throw new Fail("gone", L.S("그 기기가 없습니다.", "No such device.")); return Ok; }); add("ses.end", "host", A, (c, a) => { c.H.Auth.Revoke(a.Str("id")); return Ok; });
        add("host.kick", "host", A, (c, a) => { int n = c.H.Auth.KickAll(a.Bool("forget"), null); if (a.Bool("close")) { c.H.Cfg.Remote = false; c.H.Cfg.Upnp = false; c.H.Cfg.Wan = false; c.H.Cfg.P2p = false; c.H.Cfg.Save(); c.H.Rebind(); } return new Obj("ended", n); }); add("lock.clear", "host", A, (c, a) => { c.H.Auth.Locks.Clear(); return Ok; });
        add("acc.list", "host", A, (c, a) => c.H.Cfg.Accounts.Select(x => x.ToObj(false)).ToList(), quiet: true);
        add("acc.set", "host", A, (c, a) =>
        {
            var n = U.Clean(a.Str("name"), 32); if (n.Length < 2) throw new Fail("args", L.S("이름은 두 글자 이상 넣으세요.", "Use a name of two or more letters.")); var x = c.H.Cfg.Accounts.FirstOrDefault(y => y.Name.Equals(n, StringComparison.OrdinalIgnoreCase)); bool nw = x == null; if (nw && c.H.Cfg.Accounts.Count >= 20) throw new Fail("args", "20"); x ??= new Account { Name = n, Role = Role.View };
            if (a.Str("password") is { Length: > 0 } pw) { if (Pw.Weak(pw) is { } w) throw new Fail("args", w); x.Hash = Pw.Hash(pw); } else if (nw) throw new Fail("args", L.S("암호를 넣으세요.", "Enter a password.")); if (a.Has("role")) x.Role = Roles.Parse(a.Str("role"), x.Role); if (a.Has("term")) { if (a.Bool("term") && !Near(c)) throw new Fail("local_only", L.S("터미널 권한은 그 PC 앞에서만 줄 수 있습니다.", "Terminal permission can only be given at the PC itself.")); x.Term = a.Bool("term"); } if (a.Has("files")) x.Files = a.Bool("files"); if (a.Has("apps")) { AppsNear(c, a); x.Apps = a.Bool("apps"); } if (a.Has("auto")) { AutoNear(c, a); x.Auto = a.Bool("auto"); } if (a.Has("progs")) { ProgsNear(c, a); x.Progs = a.Bool("progs"); } if (nw) c.H.Cfg.Accounts.Add(x); c.H.Cfg.Save(); c.H.Auth.DropAccountSessions(x.Name); return x.ToObj(false);
        }, danger: true);
        add("acc.del", "host", A, (c, a) => { if (a.Str("name", "").Length == 0) throw new Fail("args", "name"); int n = c.H.Cfg.Accounts.RemoveAll(x => x.Name == a.Str("name")); c.H.Auth.DropAccountSessions(a.Str("name")); c.H.Cfg.Save(); return new Obj("removed", n); }, danger: true);
        add("acc.totp", "host", A, (c, a) => { var x = c.H.Cfg.Accounts.FirstOrDefault(y => y.Name == a.Str("name")) ?? throw new Fail("gone", L.S("그 계정이 없습니다.", "No such account.")); if (a.Bool("off")) { x.Totp = ""; c.H.Cfg.Save(); return Ok; } if (a.Str("seed") is { Length: 32 } sd) { if (Totp.Check(sd, a.Str("code"), U.Now, 0) == 0) throw new Fail("args", L.S("코드가 맞지 않습니다. PC 와 휴대폰의 시계도 확인하세요.", "Wrong code. Check the clocks too.")); x.Totp = sd; x.TotpStep = 0; c.H.Cfg.Save(); return Ok; } var s = Totp.NewSeed(); return new Obj("seed", s, "url", $"otpauth://totp/RackUp:{Uri.EscapeDataString(x.Name)}?secret={s}&issuer=RackUp"); }, danger: true);
        // ── 인증서 · 연결 코드 · 백업 ──
        add("cert.new", "host", A, (c, a) => { c.H.Web.SetCertificate(Cert.New(c.H.Cfg)); return new Obj("fp", c.H.Web.Fingerprint); }, danger: true, local: true); add("cert.set", "host", A, (c, a) => { c.H.Web.SetCertificate(Cert.Import(a.Str("pfx"), a.Str("password"), a.Str("cert"), a.Str("key"))); return new Obj("fp", c.H.Web.Fingerprint); }, danger: true, local: true);
        add("p2p.code", "host", A, (c, a) => { if (a.Bool("new") || c.H.Cfg.P2pCode.Length == 0) { c.H.Cfg.P2pCode = P2p.Code.New(); c.H.Cfg.Save(); c.H.Rebind(); } return new Obj("code", c.H.Cfg.P2pCode); }, local: true); add("p2p.open", "host", A, (c, a) => P2p.Client.Open(a.Str("code"), a.Bool("close")), local: true, quiet: true);
        add("cfg.export", "host", A, (c, a) => { var o = c.H.Cfg.ToObj(); var ui = new Obj(); foreach (var kv in c.H.Cfg.Ui) if (kv.Key != "ownerSid") ui[kv.Key] = kv.Value; o["ui"] = ui; var al = new Obj(); foreach (var kv in c.H.Cfg.Alerts) if (kv.Key != "mailPw") al[kv.Key] = kv.Value; o["alerts"] = al; return new Obj("app", "RackUp", "v", 1, "config", o); });
        add("cfg.import", "host", A, (c, a) => { var o = a.Sub("config"); if (o == null) throw new Fail("args", L.S("RackUp 설정 파일이 아닙니다.", "Not a RackUp settings file.")); if (o.Sub("alerts") is { } al && c.H.Cfg.Alerts.Has("mailPw")) al["mailPw"] = c.H.Cfg.Alerts["mailPw"]; if (o.Sub("ui") is { } ui && c.H.Cfg.Ui.Has("ownerSid")) ui["ownerSid"] = c.H.Cfg.Ui["ownerSid"]; c.H.Cfg.Apply(o); c.H.Cfg.Save(); c.H.Rebind(); return Ok; }, danger: true, local: true);
        // ── 관리 권한 · 서비스 · 방화벽 (UAC) ──
        add("host.elevate", "host", A, (c, a) => c.H.Helper.Launch(), local: true); add("host.unelevate", "host", A, (c, a) => { if (App.AsService) throw new Fail("unsupported", "service"); c.H.Helper.Stop(); return Ok; }, local: true);
        // 앱이 알려 줌: Windows 가 꺼지거나 로그아웃하는 중 (웹에서는 부를 수 없음)
        add("host.ending", "host", A, (c, a) => { if (!c.Local) throw new Fail("local_only", "pipe"); c.H.PLog?.Ending(a.Bool("logoff") ? "app" : "pc"); return Ok; }, local: true, quiet: true);
        // ── 다른 PC ──
        add("peer.list", "peer", V, (c, a) => c.H.Peers.List(c.Role >= A), quiet: true); add("peer.look", "peer", A, (c, a) => c.H.Peers.Look(U.Cut(a.Str("text", ""), 2000)), local: true, quiet: true); add("peer.set", "peer", A, (c, a) => c.H.Peers.Set(a), local: true); add("peer.del", "peer", A, (c, a) => c.H.Peers.Del(a.Str("id")), local: true); add("peer.link", "peer", A, (c, a) => c.H.Peers.Link(a.Str("id"), a.Str("pin")), local: true); add("peer.unlink", "peer", A, (c, a) => c.H.Peers.Unlink(a.Str("id")), local: true);
        add("peer.wake", "peer", Role.Operate, (c, a) => c.H.Peers.Wake(a.Str("id"))); add("peer.check", "peer", V, (c, a) => c.H.Peers.Check(a.Str("id")), quiet: true); add("peer.open", "peer", A, (c, a) => c.H.Peers.Open(a.Str("id")), local: true, quiet: true);
        add("power.log", "power", V, (c, a) => c.H.PLog.State(Math.Clamp(a.Int("days", 30), 1, 366), c.Role >= Role.Operate), quiet: true);
        add("power.days", "power", V, (c, a) => c.H.PLog.Calendar(Math.Clamp(a.Int("days", 92), 1, 400)), quiet: true);
        add("fleet.run", "peer", Role.Operate, (c, a) => c.H.Fleet.Run(c, a), quiet: true); add("fleet.list", "peer", V, (c, a) => c.H.Fleet.List(c), quiet: true);
        add("host.firewall", "host", A, (c, a) => App.Win ? Win.WNet.FwSelf(App.Exe, a.Bool("on"), new[] { a.Int("port", 47600), a.Int("wanPort", 47601) }) : Lin.LNet.FwSelf(a.Bool("on"), a.Int("port", 47600)), local: true, elevate: true);
        add("host.service", "host", A, (c, a) =>
        {
            if (!App.Win) throw new Fail("unsupported", a.Bool("on") ? "sudo rackup service on" : "sudo rackup service off"); if (!c.H.Helper.Ready && !App.AsService) c.H.Helper.Launch();
            if (!a.Bool("on")) { if (App.AsService) throw new Fail("unsupported", L.S("서비스는 'RackUp 설정' 창이나 관리자 터미널에서 끄세요: rackup service off", "Turn the service off from the app or an administrator terminal: rackup service off")); return c.H.Helper.Call("svc.remove", new Obj("data", a.Bool("data"))); }
            // 같은 포트를 서비스가 이어받게 먼저 비켜 줌. 실패하면 다시 엶
            c.H.Web.Stop(); try { var r = c.H.Helper.Call("svc.install", new Obj("config", Json.Write(c.H.Cfg.ToObj()), "secrets", Secrets(c.H.Cfg), "owner", PipeNet.UserSid)); _ = Task.Run(async () => { await Task.Delay(500); c.H.Quit(); }); return r; } catch { c.H.Web.Start(); throw; }
        }, local: true);
        add("svc.install", "host", A, (c, a) => App.Win ? Win.WService.Install(a.Str("config"), a.Sub("secrets"), a.Str("owner")) : throw new Fail("unsupported", "sudo rackup service on"), local: true, elevate: true); add("svc.remove", "host", A, (c, a) => App.Win ? Win.WService.Uninstall(a.Bool("data")) : throw new Fail("unsupported", "sudo rackup service off"), local: true, elevate: true);
    }
    /// <summary>서비스로 옮길 비밀: 사용자 키로 잠긴 것을 풀어 관리자 도우미에게 파이프로만 넘김</summary>
    public static Obj Secrets(Config c) => new("devices", c.Devices.Select(d => d.ToObj(true)).ToList(), "accounts", c.Accounts.Select(x => { var o = x.ToObj(true); o["plainSeed"] = x.Totp; return o; }).ToList(), "plainP2p", c.P2pCode, "certPfx", Cert.RawPfx());
    static bool Near(Ctx c) => c.Local || c.S?.Via == "ticket";
    /// <summary>원격 관리자는 터미널 권한을 나눠 줄 수 없음</summary>
    static void Limit(Ctx c, Grant g) { if (!Near(c)) g.Term = g.Apps = g.Auto = g.Progs = false; }
    static void AutoNear(Ctx c, Obj a) { if (a.Bool("auto") && !Near(c)) throw new Fail("local_only", L.S("규칙을 만드는 권한은 그 PC 앞에서만 줄 수 있습니다.", "Permission to make rules can only be given at the PC itself.")); }
    static void ProgsNear(Ctx c, Obj a) { if (a.Bool("progs") && !Near(c)) throw new Fail("local_only", L.S("프로그램을 다루는 권한은 그 PC 앞에서만 줄 수 있습니다.", "Permission to manage programs can only be given at the PC itself.")); }
    static void AppsNear(Ctx c, Obj a) { if (a.Bool("apps") && !Near(c)) throw new Fail("local_only", L.S("앱 권한은 그 PC 앞에서만 줄 수 있습니다.", "The app permission can only be given at the PC itself.")); }
    public static List<object> Urls(Host h) { var c = h.Cfg; var l = new List<object>(); if (!c.Remote) { l.Add($"https://127.0.0.1:{c.Port}/"); return l; } foreach (var a in App.Demo ? Demo.Addrs() : Addr.Mine()) { var n = a.Str("net"); if (n == "lan" && c.Lan || n == "vpn" && c.Vpn) l.Add("https://" + (a.Bool("v6") ? "[" + a.Str("ip") + "]" : a.Str("ip")) + ":" + c.Port + "/"); } if (c.Wan && h.Remote?.External is { Length: > 0 } x) l.Add($"https://{x}:{c.UpnpPort}/"); return l; }
    /// <summary>휴대폰 앱이 QR 로 읽는 것: 주소들 · 지문 · PIN · 연결 코드</summary>
    static string Link(Host h, string pin) { var ur = Urls(h).Cast<string>().Where(u => !u.Contains("127.0.0.1") && !u.Contains('[')).Take(4).Select(u => u[8..^1]); return "rackup://pair?h=" + Uri.EscapeDataString(string.Join(",", ur)) + "&fp=" + h.Web.Fingerprint.Replace(":", "").ToLowerInvariant() + "&pin=" + pin + "&n=" + Uri.EscapeDataString(h.Cfg.ShownName) + (h.Cfg.P2p ? "&c=" + h.Cfg.P2pCode : ""); }
    static Obj State(Ctx c)
    {
        var h = c.H; bool adm = c.Role >= Role.Admin; var o = new Obj("name", h.Cfg.ShownName, "version", App.Version, "service", App.AsService, "win", App.Win || App.Demo, "helper", h.Helper.Ready, "admin", Win.N.IsAdmin, "web", h.Web.State(), "sessions", h.Auth.Sessions().Count, "power", h.Power.State(), "agent", !App.Split || h.Pipe.Agent != null, "demo", App.Demo);
        if (!adm) return o; var cf = h.Cfg.ToObj(); cf.Remove("alerts"); cf.Remove("ui"); cf.Remove("cert"); cf.Remove("now"); cf.Remove("auto"); cf.Remove("mem"); cf.Remove("prog"); cf.Remove("care"); o["config"] = cf; o["urls"] = Urls(h); o["addrs"] = App.Demo ? Demo.Addrs() : Addr.Mine(); o["remote"] = h.Remote.State(); o["devices"] = h.Cfg.Devices.Count; o["accounts"] = h.Cfg.Accounts.Count; o["fwOk"] = !App.Win || App.Demo || Win.WNet.FwSelfOk(); o["svcInstalled"] = App.Win && !App.Demo && Win.WService.Installed(); o["svcVersion"] = App.Win && !App.Demo ? Win.WService.InstalledVersion() : ""; o["data"] = c.Local ? App.DataDir : null; o["modules"] = Modules.All.Where(m => Modules.Here(m.Id)).Select(m => new Obj("id", m.Id, "ko", m.Ko, "en", m.En, "dko", m.DescKo, "den", m.DescEn, "on", h.Cfg.IsOn(m.Id))).ToList(); return o;
    }
}
