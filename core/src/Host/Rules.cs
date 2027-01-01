// 자동화: 장면(여러 일을 한 번에, 되돌리기) · 규칙(이럴 때 → 저절로). 처음에는 하나도 없고, 만든 규칙도 켜야 돎.
//  할 수 있는 일은 이미 있는 좁은 일뿐: Now 앱의 정해진 일 · 메모리 비우기 · 서비스 켜기 · 다른 PC 깨우기 · 알림. 프로그램 경로나 명령을 적는 칸은 없음.
//  만들고 고치는 것은 '자동화' 권한(PC 앞에서만 줌), 장면을 누르는 것은 '앱' 권한. 모든 실행은 기록에 남음.
using System.Collections.Concurrent;
using System.Globalization;

namespace RackUp;

public sealed partial class Rules(Host h) : IDisposable
{
    static long Tick => Environment.TickCount64; static readonly bool Quick = Environment.GetEnvironmentVariable("RACKUP_BIND") == "127.0.0.1" && Environment.GetEnvironmentVariable("RACKUP_TEST_NOW") != null;
    static bool Near(Ctx c) => c.Local || c.S?.Via == "ticket"; public static bool Can(Ctx c) => Near(c) || c.S?.Role >= Role.Admin && c.S.Auto; bool Run_(Ctx c) => NowApps.May(c);
    public static void May(Ctx c) { if (!Can(c)) throw new Fail("forbidden", L.S("저절로 하는 일은 '자동화' 권한이 있는 관리자 접속만 정할 수 있습니다. 그 PC 앞에서 줄 수 있습니다.", "Only an admin connection with the automation permission can set this up. That permission is given at the PC.")); }
    List<Obj> Of(string k) => h.Cfg.Auto.List(k)?.OfType<Obj>().ToList() ?? new(); Obj One(string k, string id) => Of(k).FirstOrDefault(x => x.Str("id") == id) ?? throw new Fail("gone", k == "rules" ? L.S("그 규칙이 없습니다.", "No such rule.") : L.S("그 장면이 없습니다.", "No such scene."));

    // ── 모양 검사: 설정 파일에서 읽은 것도 같은 규칙으로 거름 ──
    static readonly string[] Basic = { "start", "open", "quit", "restart", "auto.on", "auto.off" }, Lvl = { "apps", "light", "standby", "all" };
    public static Obj Step(Obj s, bool rule)
    {
        string pc = U.Cut(s.Str("pc", ""), 40); switch (s.Str("do"))
        {
            case "app": { if (!NowSpec.All.TryGetValue(s.Str("app", ""), out var sp)) return null; var act = s.Str("act", ""); if (!Basic.Contains(act) && (sp.Bool("ro") || !NowSpec.Rows(sp, "actions").Any(q => q.Str("id") == act))) return null; return new Obj("do", "app", "pc", pc, "app", sp["id"], "act", act); }
            case "mem": return Lvl.Contains(s.Str("level")) ? new Obj("do", "mem", "level", s["level"]) : null; case "svc": return s.Str("act") is "start" or "restart" && U.Clean(s.Str("name"), 200) is { Length: > 0 } n ? new Obj("do", "svc", "name", n, "act", s["act"]) : null;
            case "wake": return pc.Length > 0 ? new Obj("do", "wake", "pc", pc) : null; case "wait": return new Obj("do", "wait", "secs", Math.Clamp(s.Int("secs", 5), 1, 600)); case "notify": return new Obj("do", "notify", "text", U.Clean(s.Str("text"), 200)); case "prog": return Progs.Step(s); case "scene": return rule && s.Str("id") is { Length: > 0 } id ? new Obj("do", "scene", "id", U.Cut(id, 40)) : null; default: return null;
        }
    }
    static readonly string[] Peer = { "off", "on", "restart", "sleep", "app" }, Pc = { "any", "on", "restart", "lost" };
    static Obj When(Obj w)
    {
        if (w == null) return null; string app = w.Str("app"); bool ok = app != null && NowSpec.All.ContainsKey(app); int pct = Math.Clamp(w.Int("pct", 90), 1, 100), mins = Math.Clamp(w.Int("mins", 5), 0, 1440); switch (w.Str("on"))
        {
            case "app.stop": return ok ? new Obj("on", "app.stop", "app", app, "crash", w.Bool("crash")) : null; case "app.start": return ok ? new Obj("on", "app.start", "app", app) : null;
            case "app.field": { if (!ok || NowSpec.Rows(NowSpec.All[app], "fields").FirstOrDefault(f => f.Str("id") == w.Str("field") && Ruled(f)) == null) return null; var o = new Obj("on", "app.field", "app", app, "field", w["field"], "is", w.Str("is") is "change" or "up" or "above" ? w["is"] : "eq"); if (o.Str("is") == "eq") o["value"] = U.Clean(w["value"] is bool b ? b ? "true" : "false" : Convert.ToString(w["value"], CultureInfo.InvariantCulture), 80); if (o.Str("is") == "above") o["value"] = w.Num("value"); return o; }
            case "proc.stop": case "proc.start": { var n = U.Clean(w.Str("name"), 80).Trim(); if (n.Length == 0 || n.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return null; return new Obj("on", w["on"], "name", n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? n : n + ".exe"); }
            case "svc.stop": return U.Clean(w.Str("name"), 200) is { Length: > 0 } sv ? new Obj("on", "svc.stop", "name", sv) : null; case "disk": return new Obj("on", "disk", "vol", U.Clean(w.Str("vol", ""), 60), "pct", pct); case "cpu": case "mem": return new Obj("on", w["on"], "pct", pct, "mins", mins);
            case "prog.cpu": case "prog.mem": return MemAuto.Exe(w.Str("name", "")) is { } ex ? w.Str("on") == "prog.cpu" ? new Obj("on", "prog.cpu", "name", ex, "pct", pct, "mins", mins) : new Obj("on", "prog.mem", "name", ex, "mb", Math.Clamp(w.Int("mb", 1024), 10, 1 << 20), "mins", mins) : null;
            case "peer": return Peer.Contains(w.Str("state")) ? new Obj("on", "peer", "pc", U.Cut(w.Str("pc", ""), 40), "state", w["state"]) : null; case "pc": return Pc.Contains(w.Str("state")) ? new Obj("on", "pc", "state", w["state"]) : null;
            case "spot": return new Obj("on", "spot", "spot", U.Cut(w.Str("spot", ""), 40), "state", w.Str("state") == "up" ? "up" : "down");
            case "time": return TimeOnly.TryParseExact(w.Str("at"), "HH:mm", out _) ? new Obj("on", "time", "at", w["at"], "days", (w.List("days") ?? new()).Select(x => Convert.ToInt32(x)).Where(x => x is >= 0 and < 7).Distinct().Order().Select(x => (object)x).ToList()) : null; default: return null;
        }
    }
    static bool Ruled(Obj f) => !f.Bool("priv") && f.Str("as") is "bool" or "map" or "num" or "count" or "pct";
    static Obj Item(Obj o, bool rule)
    {
        if (o == null) return null; var steps = (o.List("steps") ?? new()).OfType<Obj>().Select(s => Step(s, rule)).ToList(); if (steps.Count is 0 or > 30 || steps.Contains(null)) return null; var r = new Obj("id", U.Cut(o.Str("id", ""), 40), "name", U.Clean(o.Str("name"), 60), "steps", steps.Cast<object>().ToList());
        if (rule) { if (When(o.Sub("when")) is not { } w) return null; r["when"] = w; r["on"] = o.Bool("on"); r["max"] = Math.Clamp(o.Int("max", 3), 1, 60); r["tries"] = Math.Clamp(o.Int("tries", 1), 1, 5); } else { r["pin"] = o.Bool("pin", true); r["stop"] = o.Bool("stop"); } return r;
    }
    public static Obj Clean(Obj o) { List<object> L_(string k, bool rule) => (o.List(k) ?? new()).OfType<Obj>().Select(x => Item(x, rule)).Where(x => x?.Str("id").Length > 0).DistinctBy(x => x.Str("id")).Take(100).Cast<object>().ToList(); return new Obj("scenes", L_("scenes", false), "rules", L_("rules", true)); }
    void Save(string k, List<Obj> l) { var o = new Obj("scenes", h.Cfg.Auto["scenes"] ?? new List<object>(), "rules", h.Cfg.Auto["rules"] ?? new List<object>()); o[k] = l.Cast<object>().ToList(); h.Cfg.Auto = o; h.Cfg.Save(); _names = null; h.Fire("auto", new Obj("changed", true)); }

    // ── 만들고 고치기 ──
    public object Set(Ctx c, Obj a, bool rule)
    {
        May(c); var k = rule ? "rules" : "scenes"; var it = Item(a, rule) ?? throw new Fail("args", rule ? L.S("규칙의 '이럴 때'나 '할 일'이 맞지 않습니다.", "The trigger or the steps of the rule are not valid.") : L.S("장면에 할 일을 넣으세요.", "Add steps to the scene.")); var st = it.List("steps").OfType<Obj>().ToList(); if (it.Str("name").Length == 0) it["name"] = rule ? L.S("새 규칙", "New rule") : L.S("새 장면", "New scene");
        NeedApps(c, st); if (!Near(c) && st.Any(x => x.Str("do") == "app" && x.Str("pc").Length > 0) && c.S?.Role < Role.Admin) throw new Fail("forbidden", "admin");
        if (st.Any(x => x.Str("do") != "notify" && x.Str("do") != "wait")) Ops.Sure(c, a); var l = Of(k); if (it.Str("id").Length == 0) { if (l.Count >= 100) throw new Fail("args", "100"); it["id"] = U.B64(U.Rand(6)); l.Add(it); } else { int i = l.FindIndex(x => x.Str("id") == it.Str("id")); if (i < 0) throw new Fail("gone", L.S("이미 지운 것입니다.", "It was already deleted.")); l[i] = it; }
        lock (_st) _st.Remove(it.Str("id")); Save(k, l); return new Obj("id", it["id"]);
    }
    /// <summary>앱을 다루는 일(장면 안에 든 것도)에는 '앱' 권한이 함께 있어야 함</summary>
    void NeedApps(Ctx c, IEnumerable<Obj> st) { NeedProgs(c, st); if (!NowApps.May(c) && st.Any(x => x.Str("do") is "app" or "scene")) throw new Fail("forbidden", L.S("앱을 다루는 일을 넣으려면 '앱' 권한도 있어야 합니다.", "Steps that control apps also need the app permission.")); }
    /// <summary>프로그램을 끝내거나 묶는 일(장면 안에 든 것도)에는 '프로그램' 권한이 함께 있어야 함</summary>
    void NeedProgs(Ctx c, IEnumerable<Obj> st) { if (!Progs.May(c) && st.Any(x => x.Str("do") == "prog" || x.Str("do") == "scene" && Of("scenes").FirstOrDefault(s => s.Str("id") == x.Str("id"))?.List("steps").OfType<Obj>().Any(y => y.Str("do") == "prog") == true)) throw new Fail("forbidden", L.S("프로그램을 다루는 일을 넣으려면 '프로그램' 권한도 있어야 합니다.", "Steps that manage programs also need the program permission.")); }
    public object Del(Ctx c, string id, bool rule) { May(c); var k = rule ? "rules" : "scenes"; One(k, id); Save(k, Of(k).Where(x => x.Str("id") != id).ToList()); lock (_st) _st.Remove(id); lock (_last) _last.Remove(id); return new Obj("ok", true); }
    /// <summary>켜기는 '자동화' 권한, 끄기는 관리자면 누구나 (멈추는 쪽은 쉽게)</summary>
    public object Switch(Ctx c, Obj a) { bool on = a.Bool("on"); if (on) { May(c); Ops.Sure(c, a); } var l = Of("rules"); var i = l.FindIndex(x => x.Str("id") == a.Str("id")); if (i < 0) One("rules", a.Str("id")); if (on) NeedApps(c, l[i].List("steps").OfType<Obj>()); l[i] = Item(l[i], true); l[i]["on"] = on; lock (_st) _st.Remove(a.Str("id", "")); Save("rules", l); return new Obj("ok", true); }

    // ── 보여 주기 ──
    string PcName(string pc) { if (pc.Length == 0) return ""; try { return h.Peers.NameOf(pc); } catch { return L.S("지운 PC", "removed PC"); } }
    static string ActName(Obj sp, string act) => act switch { "start" => L.S("켜기", "Start"), "open" => L.S("창 열기", "Open window"), "quit" => L.S("끄기", "Quit"), "restart" => L.S("다시 켜기", "Restart"), "auto.on" => L.S("로그인할 때 켜기: 켬", "Start at sign-in: on"), "auto.off" => L.S("로그인할 때 켜기: 끔", "Start at sign-in: off"), _ => NowSpec.T(NowSpec.Rows(sp, "actions").FirstOrDefault(q => q.Str("id") == act)) ?? act };
    string Text(Obj s) => s.Str("do") switch { "app" => (s.Str("pc", "").Length > 0 ? PcName(s.Str("pc")) + " · " : "") + (NowSpec.All.TryGetValue(s.Str("app"), out var sp) ? sp.Str("name") + ": " + ActName(sp, s.Str("act")) : s.Str("app")), "mem" => L.S("메모리 비우기: ", "Free memory: ") + LevelName(s.Str("level")), "svc" => L.S("서비스 ", "Service ") + s.Str("name") + (s.Str("act") == "start" ? L.S(" 시작", ": start") : L.S(" 다시 시작", ": restart")), "wake" => L.S($"{PcName(s.Str("pc"))} 깨우기", $"Wake {PcName(s.Str("pc"))}"), "wait" => L.S($"{s["secs"]}초 기다리기", $"Wait {s["secs"]} s"), "notify" => L.S("알리기", "Notify") + (s.Str("text", "").Length > 0 ? ": " + s.Str("text") : ""), "prog" => Progs.StepText(s), "scene" => L.S("장면: ", "Scene: ") + (Of("scenes").FirstOrDefault(x => x.Str("id") == s.Str("id"))?.Str("name") ?? L.S("지운 장면", "deleted")), _ => "?" };
    public static string LevelName(string l) => l switch { "apps" => L.S("쉬는 앱만", "idle apps"), "light" => L.S("가볍게", "light"), "standby" => L.S("캐시", "cache"), _ => L.S("모두", "everything") };
    string Text2(Obj w)
    {
        string A() => NowSpec.All.TryGetValue(w.Str("app", ""), out var s) ? s.Str("name") : w.Str("app"); switch (w.Str("on"))
        {
            case "app.stop": return w.Bool("crash") ? L.S($"{A()} 앱이 갑자기 꺼지면", $"{A()} crashes") : L.S($"{A()} 앱이 꺼지면", $"{A()} closes"); case "app.start": return L.S($"{A()} 앱이 켜지면", $"{A()} starts"); case "proc.stop": return L.S($"{w.Str("name")} 프로그램이 모두 꺼지면", $"{w.Str("name")} is no longer running"); case "proc.start": return L.S($"{w.Str("name")} 프로그램이 켜지면", $"{w.Str("name")} starts");
            case "prog.cpu": return L.S($"{w.Str("name")} 이(가) {w["mins"]}분 동안 CPU 를 {w["pct"]}% 이상 쓰면", $"{w.Str("name")} uses {w["pct"]}% CPU or more for {w["mins"]} min"); case "prog.mem": return L.S($"{w.Str("name")} 이(가) {w["mins"]}분 동안 메모리를 {w["mb"]} MB 이상 쓰면", $"{w.Str("name")} uses {w["mb"]} MB or more for {w["mins"]} min");
            case "app.field": { var f = NowSpec.Rows(NowSpec.All[w.Str("app")], "fields").First(x => x.Str("id") == w.Str("field")); var n = A() + " · " + NowSpec.T(f); return w.Str("is") switch { "change" => L.S($"{n} 값이 바뀌면", $"{n} changes"), "up" => L.S($"{n} 값이 늘면", $"{n} goes up"), "above" => L.S($"{n} 값이 {w["value"]} 이상이 되면", $"{n} reaches {w["value"]}"), _ => L.S($"{n} 값이 ‘{Say(f, w.Str("value"))}’ 으로 바뀌면", $"{n} becomes “{Say(f, w.Str("value"))}”") }; }
            case "svc.stop": return L.S($"{w.Str("name")} 서비스가 멈추면", $"Service {w.Str("name")} stops"); case "disk": return L.S($"{(w.Str("vol").Length > 0 ? w.Str("vol") : "아무")} 드라이브가 {w["pct"]}% 이상 차면", $"{(w.Str("vol").Length > 0 ? "Drive " + w.Str("vol") : "Any drive")} is {w["pct"]}% full"); case "cpu": return L.S($"CPU 가 {w["mins"]}분 동안 {w["pct"]}% 이상이면", $"CPU stays above {w["pct"]}% for {w["mins"]} min"); case "mem": return L.S($"메모리가 {w["mins"]}분 동안 {w["pct"]}% 이상이면", $"Memory stays above {w["pct"]}% for {w["mins"]} min");
            case "peer": { var n = w.Str("pc").Length > 0 ? PcName(w.Str("pc")) : L.S("다른 PC 가", "Any other PC"); var x = w.Str("pc").Length > 0 ? n + L.S(":", "") : n; return w.Str("state") switch { "off" => L.S($"{x} 꺼지거나 응답이 없으면", $"{x} goes off or stops answering"), "on" => L.S($"{x} 켜지면", $"{x} comes on"), "restart" => L.S($"{x} 다시 시작하면", $"{x} restarts"), "sleep" => L.S($"{x} 절전에 들어가면", $"{x} goes to sleep"), _ => L.S($"{x} 켜져 있는데 RackUp 만 꺼지면", $"{x} is on but RackUp there is closed") }; }
            case "spot": { var n = w.Str("spot").Length > 0 ? h.Spots.Names().FirstOrDefault(x => x.id == w.Str("spot")).name ?? L.S("지운 곳", "a deleted place") : L.S("지켜보는 곳 가운데 하나", "any watched place"); return w.Str("state") == "up" ? L.S($"{n}: 다시 답하면", $"{n} answers again") : L.S($"{n}: 답이 없으면", $"{n} stops answering"); }
            case "pc": return w.Str("state") switch { "restart" => L.S("이 PC 가 다시 시작된 뒤", "After this PC restarts"), "lost" => L.S("이 PC 가 갑자기 꺼졌다 켜진 뒤", "After this PC went off unexpectedly"), "on" => L.S("이 PC 를 켠 뒤", "After this PC is switched on"), _ => L.S("이 PC 가 켜질 때마다", "Every time this PC comes up") }; case "time": { var d = w.List("days"); return (d.Count is 0 or 7 ? L.S("매일", "Every day") : string.Join(L.S("·", ", "), d.Select(x => (L.Ko ? "일월화수목금토"[Convert.ToInt32(x)].ToString() : new[] { "Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat" }[Convert.ToInt32(x)])))) + " " + w.Str("at"); }
        }
        return "?";
    }
    static string Say(Obj f, string v) => f.Str("as") == "bool" ? NowSpec.T(f.Sub(v == "true" ? "on" : "off")) ?? v : f.Str("as") == "map" ? NowSpec.T(f.Sub("map")?.Sub(v ?? "")) ?? v : v + NowSpec.T(f.Sub("unit"));
    List<object> Steps(Obj it) => it.List("steps").OfType<Obj>().Select(s => { var o = new Obj(); foreach (var kv in s) o[kv.Key] = kv.Value; o["say"] = Text(s); o["danger"] = Risky(s); return (object)o; }).ToList();
    static bool Risky(Obj s) => s.Str("do") == "app" && (s.Str("act") is "quit" or "restart" || NowSpec.All.TryGetValue(s.Str("app"), out var sp) && NowSpec.Rows(sp, "actions").FirstOrDefault(q => q.Str("id") == s.Str("act"))?.Int("danger") > 0) || s.Str("do") == "svc" || s.Str("do") == "prog" && s.Str("act") is "end" or "suspend" || s.Str("do") == "mem" && s.Str("level") == "all";
    public object List(Ctx c) => new Obj("can", Can(c), "run", Run_(c), "on", h.Cfg.IsOn("auto"), "rehearse", h.Cfg.Labs.Bool("rehearse"), "scenes", Of("scenes").Select(s => { var o = new Obj("id", s["id"], "name", s["name"], "pin", s["pin"], "stop", s["stop"], "steps", Steps(s)); lock (_last) if (_last.TryGetValue(s.Str("id"), out var r)) o["last"] = r.Copy(); return (object)o; }).ToList(),
        "rules", Of("rules").Select(s => { var o = new Obj("id", s["id"], "name", s["name"], "on", s["on"], "when", s["when"], "say", Text2(s.Sub("when")), "max", s["max"], "tries", s["tries"], "steps", Steps(s)); lock (_st) if (_st.TryGetValue(s.Str("id"), out var t)) { if (t.Rest > U.Now) o["rest"] = t.Rest; if (t.Busy) o["busy"] = true; } lock (_log) if (_log.LastOrDefault(x => x.Str("id") == s.Str("id")) is { } l) o["last"] = new Obj("t", l["t"], "ok", l["ok"], "test", l["test"]); return (object)o; }).ToList());
    /// <summary>만들기 창에서 고를 것: 이 PC 와 이어 둔 PC 의 앱 · 앱마다의 일과 값</summary>
    public object Choices(Ctx c)
    {
        May(c); Obj App(string id) { var sp = NowSpec.All[id]; bool ro = sp.Bool("ro"), svc = sp.Str("ctl") == "service"; var acts = new List<object>(); if (!ro && !svc) foreach (var a in Basic) acts.Add(new Obj("id", a, "label", ActName(sp, a), "danger", a is "quit" or "restart")); if (!ro) foreach (var q in NowSpec.Rows(sp, "actions")) acts.Add(new Obj("id", q["id"], "label", NowSpec.T(q), "danger", q.Int("danger") > 0, "undo", q.Has("undo"))); return new Obj("id", id, "name", sp["name"], "acts", acts, "fields", NowSpec.Rows(sp, "fields").Where(Ruled).Select(f => (object)new Obj("id", f["id"], "label", NowSpec.T(f), "as", f["as"], "opts", f.Str("as") == "bool" ? new List<object> { new Obj("v", "true", "label", Say(f, "true")), new Obj("v", "false", "label", Say(f, "false")) } : f.Str("as") == "map" ? f.Sub("map").Select(m => (object)new Obj("v", m.Key, "label", Say(f, m.Key))).ToList() : null)).ToList()); }
        var fl = (List<object>)h.Now.Fleet(new Ctx { H = h, Local = true }); return new Obj("pcs", fl.OfType<Obj>().Select(p => (object)new Obj("pc", p["pc"], "name", p["name"], "state", p.Str("state", "on"), "can", p.Str("pc") == "" || p.Bool("can"), "apps", (p.List("apps") ?? new()).OfType<Obj>().Where(x => NowSpec.All.ContainsKey(x.Str("id", ""))).Select(x => (object)App(x.Str("id"))).ToList())).ToList(), "peers", h.Peers.List(false).Select(p => (object)new Obj("id", p["id"], "name", p["name"], "wake", p["canWake"])).ToList(), "spots", h.Spots.Names().Select(x => (object)new Obj("id", x.id, "name", x.name)).ToList(), "helper", h.Helper.Ready || Win.WMem.CanAdmin || Demo.On);
    }

    // ── 할 일 하나 ──
    /// <summary>한 뒤의 되돌릴 일 · 이미 그 상태였는지를 함께 돌려줌. 안 되면 Fail</summary>
    (string note, bool already, Obj undo) Do(Obj s, string by, string body)
    {
        switch (s.Str("do"))
        {
            case "wait": { long end = Tick + s.Int("secs") * (Quick ? 50L : 1000L); while (Tick < end && !_stop) Thread.Sleep(50); return (null, false, null); }
            case "notify": h.Alerts?.Now("rule:" + by + ":" + Tick, "info", s.Str("text", "").Length > 0 ? s.Str("text") : by, body ?? "", "auto/log"); return (null, false, null);
            case "mem": { var r = (Obj)Ops.Self(h, "mem.clean", new Obj("what", MemAuto.Level(s.Str("level")), "skip", h.Cfg.Mem.Strs("skip"))); h.Mem?.Did(by, r); return (L.S($"{U.Size(r.Num("freed"))} 비움", $"freed {U.Size(r.Num("freed"))}"), false, null); }
            case "svc": { var st = ((Obj)Ops.Self(h, "svc.detail", new Obj("name", s["name"]))).Str("state"); if (s.Str("act") == "start" && st == "running") return (null, true, null); Ops.Self(h, "svc.act", new Obj("name", s["name"], "act", s["act"])); return (null, false, null); }
            case "wake": { var p = h.Peers.List(false).FirstOrDefault(x => x.Str("id") == s.Str("pc")) ?? throw new Fail("gone", L.S("목록에 없는 PC 입니다.", "That PC is not in the list.")); if (p.Str("state") == "on") return (null, true, null); h.Peers.Wake(s.Str("pc")); return (null, false, null); }
            case "app": return AppStep(s, by); case "prog": return h.Progs.Auto(s);
        }
        throw new Fail("args", "do");
    }
    (string, bool, Obj) AppStep(Obj s, string by)
    {
        string pc = s.Str("pc", ""), id = s.Str("app"), act = s.Str("act"); var sp = NowSpec.Get(id); var c = new Ctx { H = h, Local = true, Auto = true, By = by }; Obj row; if (pc.Length == 0) row = h.Now.Fresh(id, !Basic.Contains(act));
        else { var st = h.Peers.List(false).FirstOrDefault(x => x.Str("id") == pc) ?? throw new Fail("gone", L.S("목록에 없는 PC 입니다.", "That PC is not in the list.")); if (st.Str("state") != "on" && !Demo.On) throw new Fail("off", L.S("그 PC 가 꺼져 있습니다.", "That PC is off.")); Obj Get(bool w) => (h.Peers.Ask(pc, "now.list", new Obj("brief", true, "wait", w)) as Obj)?.List("apps")?.OfType<Obj>().FirstOrDefault(x => x.Str("id") == id); row = Demo.On ? h.Now.Fresh(id, !Basic.Contains(act)) : Get(false); if (row == null || row.Long("at") == 0 && !Basic.Contains(act)) row = Get(true) ?? throw new Fail("gone", L.S("그 PC 에 설치되어 있지 않습니다.", "Not installed on that PC.")); }
        var q = NowSpec.Rows(sp, "actions").FirstOrDefault(x => x.Str("id") == act); bool run = row.Bool("run"), offered = row.List("acts")?.OfType<Obj>().Any(x => x.Str("id") == act) == true; var un = q?.Str("undo"); bool wasUn = un != null && row.List("acts")?.OfType<Obj>().Any(x => x.Str("id") == un) == true; bool already = act switch { "start" => run, "quit" => !run, "auto.on" => row.Sub("auto").Bool("on"), "auto.off" => !row.Sub("auto").Bool("on"), "open" or "restart" => false, _ => !offered && wasUn }; if (already) return (null, true, null);
        if (pc.Length == 0 && act is "start" or "restart" && h.Col.Procs().Any(p => p.Str("name", "").StartsWith(id + "-", StringComparison.OrdinalIgnoreCase) && p.Str("name").Contains("Setup", StringComparison.OrdinalIgnoreCase))) throw new Fail("busy", L.S("지금 이 앱을 설치하고 있어 켜지 않았습니다.", "Not started because it is being installed right now."));
        var a = new Obj("id", id, "act", act, "confirm", true); var r = (Obj)(pc.Length == 0 || Demo.On ? h.Now.Do(c, a) : h.Peers.Ask(pc, "now.act", a)); if (act is "start" or "restart" && r.Sub("app")?.Bool("run") == false) throw new Fail("start", L.S("켰지만 바로 꺼졌습니다.", "It was started but is not running."));
        var back = act switch { "start" => "quit", "quit" => "start", "auto.on" => "auto.off", "auto.off" => "auto.on", _ => wasUn ? null : un };   // 하기 전에도 되돌릴 수 있었던 것은 우리가 한 일이 아니므로 되돌리지 않음
        return (r.Str("text") ?? r.Str("note"), false, back == null ? null : new Obj("do", "app", "pc", pc, "app", id, "act", back));
    }

    // ── 장면 ──
    sealed class Run { public string Id, Name; public long T, End; public bool Undoing, Ok; public List<Obj> Steps = new(), Back = new(); public string Who; public Obj Copy() { lock (this) return new Obj("t", T, "end", End, "undoing", Undoing, "ok", Ok, "by", Who, "undo", End > 0 ? Back.Count : 0, "steps", Steps.Select(x => { var o = new Obj(); foreach (var kv in x) o[kv.Key] = kv.Value; return (object)o; }).ToList()); } }
    readonly Dictionary<string, Run> _last = new(); string P => Path.Combine(App.DataDir, "auto-state.json");
    public object Scene(Ctx c, Obj a, bool undo)
    {
        if (!Run_(c)) throw new Fail("forbidden", L.S("이 접속에는 앱을 다루는 권한이 없습니다. 그 PC 앞에서 줄 수 있습니다.", "This connection may not control apps. That permission is given at the PC.")); var s = One("scenes", a.Str("id")); Run was; lock (_last) _last.TryGetValue(s.Str("id"), out was); NeedProgs(c, undo && was != null ? was.Back : s.List("steps").OfType<Obj>()); if (undo && (was == null || was.Back.Count == 0)) throw new Fail("args", L.S("되돌릴 것이 없습니다.", "Nothing to undo.")); if (s.List("steps").OfType<Obj>().Any(Risky)) Ops.Sure(c, a);
        var r = Begin(s, c.Who, undo ? was : null); if (a.Bool("wait") || Demo.On) r.Item2.Wait(600000); return new Obj("id", s["id"], "last", r.Item1.Copy());
    }
    (Run, Task) Begin(Obj s, string who, Run undoOf)
    {
        var id = s.Str("id"); var list = undoOf != null ? Enumerable.Reverse(undoOf.Back).ToList() : s.List("steps").OfType<Obj>().ToList(); var r = new Run { Id = id, Name = s.Str("name"), T = U.Now, Undoing = undoOf != null, Who = who, Steps = list.Select(x => new Obj("say", Text(x), "state", "wait")).ToList() }; lock (_last) { if (_last.TryGetValue(id, out var o) && o.End == 0) throw new Fail("busy", L.S("이 장면을 지금 하고 있습니다.", "This scene is already running.")); _last[id] = r; } var lang = L.Lang;
        void Tell() => h.Fire("auto", new Obj("scene", id)); Tell(); return (r, Task.Factory.StartNew(() =>
        {
            L.Lang = lang; bool all = true; var by = (undoOf != null ? L.S("되돌리기: ", "Undo: ") : L.S("장면: ", "Scene: ")) + r.Name; try { for (int i = 0; i < list.Count; i++) { var x = r.Steps[i]; lock (r) x["state"] = "run"; Tell(); try { var (note, already, back) = Do(list[i], by, null); lock (r) { x["state"] = already ? "same" : "ok"; if (note != null) x["note"] = note; if (back != null && undoOf == null) r.Back.Add(back); else if (back == null && !already && list[i].Str("do") == "app" && undoOf == null) x["keep"] = true; } } catch (Exception ex) { all = false; lock (r) { x["state"] = "bad"; x["note"] = U.Clean(ex.GetBaseException().Message, 200); } if (undoOf != null) lock (r) r.Back.Insert(0, list[i]); if (s.Bool("stop") && undoOf == null) { lock (r) foreach (var y in r.Steps.Skip(i + 1)) y["state"] = "skip"; break; } } Tell(); } } finally { lock (r) { r.Ok = all; r.End = U.Now; } }
            Log_(new Obj("t", r.T, "kind", undoOf != null ? "undo" : "scene", "id", id, "name", r.Name, "why", who, "ok", all, "steps", r.Copy()["steps"])); SaveState(); Tell();
        }, TaskCreationOptions.LongRunning));
    }

    // ── 규칙 돌리기 ──
    sealed class St { public readonly List<long> Runs = new(); public long Rest; public bool Busy, Told; } readonly Dictionary<string, St> _st = new(); St Of_(string id) { lock (_st) { if (!_st.TryGetValue(id, out var s)) _st[id] = s = new(); return s; } }
    readonly BlockingCollection<(string on, Obj d)> _q = new(500); Thread _t; volatile bool _stop; HashSet<string> _names; bool Live(string on) { var n = _names ??= Of("rules").Where(r => r.Bool("on")).Select(r => r.Sub("when").Str("on")).ToHashSet(); return n.Contains(on); }
    public bool Watches(string app) => Of("rules").Any(r => r.Bool("on") && r.Sub("when").Str("app") == app && r.Sub("when").Str("on") == "app.field"); public bool WatchesField(string app, string f) => Of("rules").Any(r => r.Bool("on") && r.Sub("when").Str("app") == app && r.Sub("when").Str("field") == f);
    /// <summary>있었던 일을 줄에 넣기만 함 (부른 쪽을 붙잡지 않음)</summary>
    public void On(string on, Obj d) { if (!_stop && Live(on)) _q.TryAdd((on, d)); }
    public void Start() { if (!App.Win && !Demo.On) return; /* 리눅스에는 아직 없는 기능: 1초마다 깨어나지 않게 */ LoadState(); if (Demo.On) { Seed(); return; } _t = new Thread(() => { while (!_stop) try { if (_q.TryTake(out var e, 1000)) Match(e.on, e.d); } catch (ObjectDisposedException) { return; } catch (Exception ex) { Log.Write("rules: " + ex.Message); } }) { IsBackground = true, Name = "rules" }; _t.Start(); }
    public void Dispose() { _stop = true; _t?.Join(1500); SaveState(); }
    void Match(string on, Obj d)
    {
        if (!h.Cfg.IsOn("auto") || h.PLog?.Going is { } g && g != "sleep") return; foreach (var r in Of("rules").Where(r => r.Bool("on") && r.Sub("when").Str("on") == on))
        {
            var w = r.Sub("when"); bool Eq(string k) => string.Equals(w.Str(k), d.Str(k), StringComparison.OrdinalIgnoreCase); bool hit = on switch
            {
                "app.stop" => Eq("app") && (!w.Bool("crash") || d.Bool("crash")), "app.start" => Eq("app"), "proc.stop" or "proc.start" or "svc.stop" => Eq("name"), "peer" => (w.Str("pc") == "" || Eq("pc")) && Eq("state"), "spot" => (w.Str("spot") == "" || Eq("spot")) && Eq("state"), "pc" => w.Str("state") == "any" || Eq("state"), "disk" or "cpu" or "mem" or "time" or "prog.cpu" or "prog.mem" => d.Str("rule") == r.Str("id"),
                "app.field" => Eq("app") && Eq("field") && w.Str("is") switch { "change" => true, "up" => d.Num("v") > Num(d["from"]), "above" => Num(d["v"]) >= w.Num("value") && Num(d["from"]) < w.Num("value"), _ => Str(d["v"]).Equals(w.Str("value"), StringComparison.OrdinalIgnoreCase) }, _ => false
            }; if (hit) Fire(r, d.Str("body"), false);
        }
    }
    static double Num(object v) => v is string s ? double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : 0 : v == null ? 0 : v is bool b ? b ? 1 : 0 : Convert.ToDouble(v, CultureInfo.InvariantCulture); static string Str(object v) => v is bool b ? b ? "true" : "false" : Convert.ToString(v, CultureInfo.InvariantCulture) ?? "";
    public object Test(Ctx c, Obj a) { May(c); var r = One("rules", a.Str("id")); if (r.List("steps").OfType<Obj>().Any(x => x.Str("do") is not ("notify" or "wait"))) Ops.Sure(c, a); if (!NowApps.May(c) && r.List("steps").OfType<Obj>().Any(x => x.Str("do") is "app" or "scene")) throw new Fail("forbidden", "apps"); var t = Fire(r, null, true); if (t == null) throw new Fail("busy", L.S("이 규칙을 지금 하고 있습니다.", "This rule is running right now.")); if (a.Bool("wait") || Demo.On) t.Wait(300000); return new Obj("ok", true); }
    Task Fire(Obj r, string body, bool test)
    {
        var id = r.Str("id"); var s = Of_(id); long now = U.Now; int max = r.Int("max", 3); lock (s)
        {
            if (s.Busy) return null; if (!test)
            {
                if (s.Rest > now) return null; s.Runs.RemoveAll(x => now - x >= 3600); if (s.Runs.Count >= max) { s.Rest = s.Runs[0] + 3600; if (!s.Told) { s.Told = true; h.Alerts?.Now("rule:rest:" + id + ":" + now, "warn", L.S($"규칙을 잠시 멈췄습니다: {r.Str("name")}", $"Rule paused: {r.Str("name")}"), L.S($"한 시간에 {max}번을 넘었습니다. 같은 일이 되풀이되고 있으니 확인해 보세요.", $"More than {max} times in an hour. Something keeps happening, please check."), "auto/log"); Log_(new Obj("t", now, "kind", "rest", "id", id, "name", r["name"], "why", Text2(r.Sub("when")), "ok", false, "steps", new List<object>())); h.Fire("auto", new Obj("rule", id)); } return null; } s.Told = false; s.Runs.Add(now);
            } s.Busy = true;
        }
        h.Fire("auto", new Obj("rule", id)); return Task.Factory.StartNew(() =>
        {
            if (!test && r.Sub("when").Str("on") == "app.stop") { long end = Tick + (Quick ? 200 : 4000); while (Tick < end && !_stop) Thread.Sleep(50); }   // 다시 켜는 중(업데이트 · 언어 바꾸기)일 수 있어 조금 기다렸다가 봄
            bool all = true; var res = new List<object>(); var by = L.S("규칙: ", "Rule: ") + r.Str("name"); var why = Text2(r.Sub("when")); try
            {
                foreach (var x in r.List("steps").OfType<Obj>())
                {
                    var o = new Obj("say", Text(x)); res.Add(o); int tries = x.Str("do") is "notify" or "wait" ? 1 : r.Int("tries", 1); for (int i = 1; ; i++) try
                    {
                        if (x.Str("do") == "scene") { var sc = One("scenes", x.Str("id")); var (run, t) = Begin(sc, by, null); t.Wait(600000); if (!run.Ok) throw new Fail("scene", L.S("장면의 일부를 하지 못했습니다.", "Part of the scene failed.")); o["state"] = "ok"; } else { var (note, already, _) = Do(x, r.Str("name"), x.Str("text", "").Length > 0 ? L.S("규칙: ", "Rule: ") + why : why + (body == null ? "" : " · " + body)); o["state"] = already ? "same" : "ok"; if (note != null) o["note"] = note; } if (i > 1) o["try"] = i; break;
                    }
                    catch (Exception ex) { o["state"] = "bad"; o["note"] = U.Clean(ex.GetBaseException().Message, 200); o["try"] = i; if (i >= tries || _stop) { all = false; break; } long end = Tick + (Quick ? 200 : 5000L * i); while (Tick < end && !_stop) Thread.Sleep(50); }
                }
            }
            finally { lock (s) s.Busy = false; Log_(new Obj("t", now, "kind", "rule", "id", id, "name", r["name"], "why", why + (body == null ? "" : " · " + body), "ok", all, "test", test, "steps", res)); if (!all) h.Alerts?.Now("rule:bad:" + id + ":" + now, "warn", L.S($"규칙이 끝까지 하지 못했습니다: {r.Str("name")}", $"Rule did not finish: {r.Str("name")}"), string.Join(" · ", res.OfType<Obj>().Where(x => x.Str("state") == "bad").Select(x => x.Str("say") + ": " + x.Str("note"))), "auto/log"); h.Audit?.Add(L.S("규칙", "Rule"), "", "", "rule.run", r.Str("name") + (test ? " · test" : ""), all); h.Fire("auto", new Obj("rule", id)); }
        }, TaskCreationOptions.LongRunning);
    }

    // ── 스스로 살펴볼 것 (수집기가 1 ~ 15초마다 부름. 그런 규칙이 있을 때만 봄) ──
    readonly Dictionary<string, bool> _was = new(); readonly Dictionary<string, long> _hold = new(); long _diskAt = -1L << 40, _svcAt = -1L << 40; string _min = "";
    public void Look(Obj st)
    {
        if (Demo.On || !h.Cfg.IsOn("auto")) return; foreach (var k in new[] { "cpu", "mem" }) if (Live(k)) foreach (var r in Of("rules").Where(r => r.Bool("on") && r.Sub("when").Str("on") == k)) { var w = r.Sub("when"); double v = st.Sub(k)?.Num("pct") ?? 0; var key = r.Str("id"); if (v < w.Int("pct")) { _hold.Remove(key); if (v < w.Int("pct") - 5) _was[key] = false; continue; } if (!_hold.TryGetValue(key, out var at)) _hold[key] = at = U.Now; if (U.Now - at >= w.Int("mins") * 60 && !_was.GetValueOrDefault(key)) { _was[key] = true; On(k, new Obj("rule", key, "body", $"{v:0}%")); } }
        if (Live("proc.stop") || Live("proc.start")) { var ps = h.Col.Procs().Select(p => p.Str("name")).ToHashSet(StringComparer.OrdinalIgnoreCase); foreach (var n in Of("rules").Where(r => r.Bool("on") && r.Sub("when").Str("on").StartsWith("proc.")).Select(r => r.Sub("when").Str("name")).Distinct(StringComparer.OrdinalIgnoreCase)) { bool now = ps.Contains(n); var key = "p:" + n.ToLowerInvariant(); if (_was.TryGetValue(key, out var was) && was != now) On(now ? "proc.start" : "proc.stop", new Obj("name", n)); _was[key] = now; } }
        if (Live("prog.cpu") || Live("prog.mem")) { var ps = h.Col.Procs(); foreach (var r in Of("rules").Where(r => r.Bool("on") && r.Sub("when").Str("on") is "prog.cpu" or "prog.mem")) { var w = r.Sub("when"); bool cpu = w.Str("on") == "prog.cpu"; var key = r.Str("id"); var l = ps.Where(p => p.Str("name").Equals(w.Str("name"), StringComparison.OrdinalIgnoreCase)); double v = cpu ? l.Sum(p => p.Num("cpu")) : l.Sum(p => p.Num("mem")) / 1048576, lim = cpu ? w.Int("pct") : w.Int("mb"); if (v < lim) { _hold.Remove(key); if (v < lim * 0.9) _was[key] = false; continue; } if (!_hold.TryGetValue(key, out var at)) _hold[key] = at = U.Now; if (U.Now - at >= w.Int("mins") * 60 && !_was.GetValueOrDefault(key)) { _was[key] = true; On(w.Str("on"), new Obj("rule", key, "body", cpu ? $"{v:0}%" : $"{v:0} MB")); } } }
        if (Live("svc.stop") && Tick - _svcAt > (Quick ? 1000 : 30000)) { _svcAt = Tick; try { var l = App.Win ? Win.WServices.List(false) : Lin.LServices.List(); foreach (var n in Of("rules").Where(r => r.Bool("on") && r.Sub("when").Str("on") == "svc.stop").Select(r => r.Sub("when").Str("name")).Distinct(StringComparer.OrdinalIgnoreCase)) { var s = l.FirstOrDefault(x => x.Str("name").Equals(n, StringComparison.OrdinalIgnoreCase)); if (s == null) continue; bool up = s.Str("state") != "stopped"; var key = "s:" + n.ToLowerInvariant(); if (_was.TryGetValue(key, out var was) && was && !up) On("svc.stop", new Obj("name", n)); _was[key] = up; } } catch { } }
        if (Live("disk") && Tick - _diskAt > 60000) { _diskAt = Tick; var vs = App.Win ? Win.WDisks.Volumes() : Lin.LDisks.Volumes(); foreach (var r in Of("rules").Where(r => r.Bool("on") && r.Sub("when").Str("on") == "disk")) { var w = r.Sub("when"); var full = vs.Where(v => v.Str("kind") == "fixed" && v.Long("total") > 0 && (w.Str("vol") == "" || v.Str("id") == w.Str("vol"))).Select(v => (id: v.Str("id"), p: 100.0 * (v.Long("total") - v.Long("free")) / v.Long("total"))).Where(x => x.p >= w.Int("pct") - (_was.GetValueOrDefault(r.Str("id")) ? 2 : 0)).ToList(); bool now = full.Count > 0; if (now && !_was.GetValueOrDefault(r.Str("id"))) On("disk", new Obj("rule", r["id"], "body", string.Join(", ", full.Select(x => $"{x.id} {x.p:0}%")))); _was[r.Str("id")] = now; } }
        var t = DateTime.Now; var m = t.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture); if (m == _min) return; bool first = _min.Length == 0; _min = m; if (!first && Live("time")) foreach (var r in Of("rules").Where(r => r.Bool("on") && r.Sub("when").Str("on") == "time")) { var w = r.Sub("when"); var d = w.List("days"); if (w.Str("at") == m[11..] && (d.Count == 0 || d.Any(x => Convert.ToInt32(x) == (int)t.DayOfWeek))) On("time", new Obj("rule", r["id"])); }
    }

    // ── 기록 ──
    readonly List<Obj> _log = new(); void Log_(Obj o) { lock (_log) { _log.Add(o); if (_log.Count > 600) _log.RemoveRange(0, 100); } SaveState(); h.Fire("auto", new Obj("log", true)); }
    public object Logs(int max) { lock (_log) return Enumerable.Reverse(_log).Take(max).ToList(); }
    void SaveState() { if (Demo.On) return; try { string t; lock (_log) lock (_last) t = Json.Write(new Obj("log", _log.Cast<object>().ToList(), "back", _last.Values.Where(r => r.End > 0 && r.Back.Count > 0).Select(r => (object)new Obj("id", r.Id, "name", r.Name, "t", r.T, "end", r.End, "ok", r.Ok, "who", r.Who, "undoing", r.Undoing, "steps", r.Steps.Cast<object>().ToList(), "back", r.Back.Cast<object>().ToList())).ToList())); lock (P0) Store.Write(P, t); } catch (Exception ex) { Log.Write("auto state: " + ex.Message); } } static readonly object P0 = new();
    void LoadState() { if (Demo.On) return; Store.Read(P, t => { var o = Json.ParseObj(t); _log.Clear(); _last.Clear(); _log.AddRange((o.List("log") ?? new()).OfType<Obj>()); foreach (var x in (o.List("back") ?? new()).OfType<Obj>()) { var back = (x.List("back") ?? new()).OfType<Obj>().Select(s => Step(s, false)).Where(s => s != null).ToList(); _last[x.Str("id")] = new Run { Id = x.Str("id"), Name = x.Str("name"), T = x.Long("t"), End = Math.Max(1, x.Long("end")), Ok = x.Bool("ok"), Who = x.Str("who"), Undoing = x.Bool("undoing"), Steps = (x.List("steps") ?? new()).OfType<Obj>().ToList(), Back = back }; } }); }
    void Seed()
    {
        if (Of("scenes").Count > 0) return; long n = U.Now; Obj A(string app, string act, string pc = "") => new("do", "app", "pc", pc, "app", app, "act", act); h.Cfg.Auto = Clean(new Obj("scenes", new List<object> { new Obj("id", "game", "name", L.S("게임 시작", "Game time"), "steps", new List<object> { A("GOptiNow", "start"), new Obj("do", "mem", "level", "standby"), A("ReNow", "start"), A("SNCNow", "quit", "demo1") }), new Obj("id", "night", "name", L.S("자기 전", "Good night"), "steps", new List<object> { A("ReNow", "quit"), A("SNCNow", "start"), new Obj("do", "notify", "text", L.S("잘 자요. 서버는 켜 두었습니다.", "Good night. The server stays on.")) }), new Obj("id", "nas", "name", L.S("거실 PC 깨우기", "Wake the living room PC"), "steps", new List<object> { new Obj("do", "wake", "pc", "demo2") }) },
            "rules", new List<object> { new Obj("id", "keep", "name", L.S("서버 지키기", "Keep the server up"), "on", true, "tries", 3, "max", 3, "when", new Obj("on", "app.stop", "app", "SNCNow", "crash", true), "steps", new List<object> { A("SNCNow", "start"), new Obj("do", "notify", "text", "") }), new Obj("id", "full", "name", L.S("자료 드라이브가 차면", "Data drive full"), "on", true, "when", new Obj("on", "disk", "vol", "D:", "pct", 90), "steps", new List<object> { new Obj("do", "notify", "text", L.S("D: 를 정리할 때입니다", "Time to tidy up D:")) }), new Obj("id", "eve", "name", L.S("밤 11시 장면", "Scene at 11 pm"), "on", false, "when", new Obj("on", "time", "at", "23:00", "days", new List<object> { 0, 1, 2, 3, 4 }), "steps", new List<object> { new Obj("do", "scene", "id", "night") }) }));
        _log.Add(new Obj("t", n - 90000, "kind", "scene", "id", "game", "name", L.S("게임 시작", "Game time"), "why", "Galaxy S26", "ok", true, "steps", new List<object> { new Obj("say", "GameSup: " + L.S("켜기", "Start"), "state", "ok"), new Obj("say", L.S("메모리 비우기: 캐시", "Free memory: cache"), "state", "ok", "note", L.S("6.2 GB 비움", "freed 6.2 GB")), new Obj("say", "Rewynd: " + L.S("켜기", "Start"), "state", "same") })); _log.Add(new Obj("t", n - 7200, "kind", "rule", "id", "keep", "name", L.S("서버 지키기", "Keep the server up"), "why", L.S("SyncPier 앱이 갑자기 꺼지면", "SyncPier crashes"), "ok", true, "steps", new List<object> { new Obj("say", "SyncPier: " + L.S("켜기", "Start"), "state", "ok", "try", 2), new Obj("say", L.S("알리기", "Notify"), "state", "ok") }));
    }
}
