// 예시 화면의 Now 앱: 진짜 앱을 찾지도 부르지도 않고, 앱이 답했을 법한 JSON 을 만들어 같은 길로 보여 줌. 공개한 앱만 씀
namespace RackUp;

public static class NowDemo
{
    static readonly object Lk = new(); static readonly long T0 = U.Now; static readonly Dictionary<string, (string ver, long since, double cpu, int mb, bool auto)> A = new() { ["SNCNow"] = ("1.1.0", T0 - 86400 * 3, 0.4, 62, true), ["PlayNowHost"] = ("1.4.0", T0 - 86400 * 5, 6.2, 214, true), ["ReNow"] = ("1.10.1", T0 - 7300, 1.8, 148, true), ["MemNow"] = ("1.6.0", 0, 0, 0, false), ["AlarmNow"] = ("1.6.0", T0 - 86400 * 3, 0, 31, true), ["NetNow"] = ("1.6.0", 0, 0, 0, false), ["GOptiNow"] = ("1.6.0", 0, 0, 0, false), ["StoraNow"] = ("1.7.0", 0, 0, 0, false), ["DeckNow"] = ("1.7.0", T0 - 5400, 0.2, 77, true), ["ControlNow"] = ("1.6.0", T0 - 86400 * 3, 0.1, 28, true), ["LauncherNow"] = ("1.8.0", 0, 0, 0, false) };
    static bool _srv = true, _alert = true, _tuned; static string _role = "both"; static Obj Ok => new("ok", true); static List<object> L_(params object[] a) => a.ToList();
    public static object Do(Host h, string what, Obj a)
    {
        lock (Lk)
        {
            var id = a.Str("id"); switch (what)
            {
                case "scan": return new Obj("apps", A.Select((x, i) => (object)new Obj("id", x.Key, "dir", @"C:\Program Files\" + NowSpec.Base(NowSpec.Get(x.Key)), "ver", x.Value.ver, "src", "setup", "all", true, "pids", x.Value.since > 0 ? L_(20100 + i * 4) : L_(), "tree", L_(), "since", x.Value.since, "cpu", x.Value.cpu, "mem", x.Value.mb * 1048576L, "io", 0, "conns", x.Key == "SNCNow" ? 2 : x.Key == "PlayNowHost" ? 4 : 0, "auto", new Obj("on", x.Value.auto, "can", x.Key is not ("PlayNowHost" or "LauncherNow")), "err", x.Key == "DeckNow" ? new Obj("t", T0 - 4000, "text", L.S("태블릿 연결 실패: 응답 없음", "Tablet connection failed: no answer")) : null)).ToList(), "other", L_(), "ended", L_(), "elevated", false);
                case "status": return Status(id, a.Str("status")) is { } d ? new Obj("data", d, "code", id == "MemNow" && a.Str("status") == "alert" && !_alert ? 1L : 0L) : new Obj("off", true);
                case "start": { var x = A[id]; A[id] = (x.ver, x.since > 0 ? x.since : U.Now, 0.3, 40, x.auto); return Ok; } case "quit": case "kill": { var x = A[id]; A[id] = (x.ver, 0, 0, 0, x.auto); return Ok; } case "auto": { var x = A[id]; A[id] = (x.ver, x.since, x.cpu, x.mb, a.Bool("on")); return Ok; }
                case "act": switch (id + "/" + a.Str("act")) { case "SNCNow/server.on": _srv = true; break; case "SNCNow/server.off": _srv = false; break; case "MemNow/alert.on": _alert = true; break; case "MemNow/alert.off": _alert = false; break; case "GOptiNow/apply": _tuned = true; break; case "GOptiNow/revert": _tuned = false; break; case var s when s.StartsWith("SNCNow/role."): _role = s[12..]; break; case "StoraNow/junk": return h.Jobs.Start("now", "SpaceUp", j => { Thread.Sleep(900); j.Result = new Obj("ok", true, "text", L.S("정리할 수 있는 파일 17 GB", "17 GB can be cleaned")); }).ToObj(); } return Ok;
                case "log": return new Obj("lines", L_("2026-12-24 09:12:03 " + L.S("켜짐", "started"), "2026-12-24 09:12:05 " + L.S("준비됨", "ready")), "file", "log.txt"); case "report": return new Obj("name", id + "-report.zip", "data", "UEsFBgAAAAAAAAAAAAAAAAAAAAAAAA=="); case "check": throw new Fail("demo", L.S("예시 화면입니다.", "This is a demo."));
                case "launch": return h.Jobs.Start("now", L.S("새 버전 확인", "Checking for updates"), j => { Thread.Sleep(900); if (a.Str("act") == "list") j.Result = new Obj("apps", A.Select(x => (object)new Obj("id", x.Key, "ver", x.Value.ver, "latest", x.Key == "DeckNow" ? "1.7.1" : x.Value.ver, "update", x.Key == "DeckNow", "installed", true)).ToList()); else { lock (Lk) { var x = A.GetValueOrDefault(a.Str("id")); if (x.ver != null) A[a.Str("id")] = ("1.7.1", x.since, x.cpu, x.mb, x.auto); } j.Result = new Obj("text", L.S("설치했습니다.", "Installed.")); } }).ToObj();
            }
            throw new Fail("no_op", what);
        }
    }
    static object Status(string id, string st) => (id + "/" + st) switch
    {
        "SNCNow/role" => new Obj("role", _role, "server", _role != "client", "client", _role != "server", "pending", L_()), "SNCNow/server" => _role == "client" ? new Obj("ok", false, "error", "server-disabled", "role", "client") : new Obj("on", _srv, "running", _srv, "name", "NAMU-PC", "sftp", true, "sftpPort", 22, "ftp", false, "ftpPort", 21, "dav", true, "davPort", 8080, "now", true, "nowPort", 7980, "lanOnly", true, "addresses", L_("192.168.0.24"), "users", L_("family", "tv"), "autostart", true), "SNCNow/links" => L_(new Obj("id", "a")),
        "PlayNowHost/st" => new Obj("state", "streaming", "clients", 1, "app", "Desktop", "client", new Obj("name", "Galaxy S26", "width", 2340, "height", 1080, "fps", 120, "hdr", true), "pairing", false),
        "MemNow/mem" => new Obj("total", 32L << 30, "available", 14L << 30, "compressed", 2L << 30, "load", 56), "MemNow/alert" => new Obj("pct", "90"), "AlarmNow/next" => new Obj("at", DateTime.Now.Date.AddDays(1).AddHours(8).ToString("yyyy-MM-dd HH:mm"), "label", L.S("출근", "Work")), "AlarmNow/all" => new Obj("on", 2, "n", 3),
        "NetNow/fw" => L_(new Obj("current", true, "enabled", true)), "NetNow/mine" => L_(new Obj("name", "FireGuard: block game.exe (out)", "action", "block", "enabled", true), new Obj("name", "FireGuard: allow TCP 8096", "action", "allow", "enabled", true)), "GOptiNow/st" => new Obj("recommended", 12, "recommendedOn", _tuned ? 12 : 7, "backups", _tuned ? 5 : 0, "powerPlan", L.S("균형 조정", "Balanced"), "profiles", 3), "GOptiNow/alert" => new Obj(),
        "StoraNow/drv" => L_(new Obj("free", 214L << 30), new Obj("free", 317L << 30)), "ControlNow/pad" => new Obj("n", 1), _ => null
    };
    public static List<Obj> Events() => new() { new("t", T0 - 86400 * 3, "id", "SNCNow", "kind", "start"), new("t", T0 - 90000, "id", "PlayNowHost", "kind", "field", "f", "state", "from", "idle", "v", "streaming"), new("t", T0 - 82000, "id", "PlayNowHost", "kind", "field", "f", "state", "from", "streaming", "v", "idle"), new("t", T0 - 7400, "id", "ReNow", "kind", "crash", "code", 0xC0000005L), new("t", T0 - 7300, "id", "ReNow", "kind", "start"), new("t", T0 - 5400, "id", "DeckNow", "kind", "act", "act", "start", "by", "Galaxy S26"), new("t", T0 - 1200, "id", "PlayNowHost", "kind", "field", "f", "state", "from", "connected", "v", "streaming") };
}
