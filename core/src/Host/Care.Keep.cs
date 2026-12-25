// 약속: "C: 는 늘 20 GB 넘게" 처럼 지키고 싶은 상태를 정해 두면, 지켜지는지 보고 깨지면 정해 둔 일을 함.
//  규칙과 다른 점: 언제부터 지켜졌는지 · 지금 얼마나 여유가 있는지 보이고, 일을 한 뒤 정말 지켜졌는지 다시 봄.
//  할 수 있는 일은 규칙보다 좁음: 지우기 · 끝내기 · 끄기는 없음 (찌꺼기는 얼마나 되는지 세기만). 만드는 권한은 규칙과 같은 '자동화'.
namespace RackUp;

public sealed partial class Care
{
    static readonly string[] Kinds = { "disk", "temp", "mem", "proc", "svc", "up" };
    /// <summary>약속이 할 수 있는 일. 여기 없는 것(끝내기 · 멈추기 · 앱 끄기 · 장면 …)은 저장되지 않음</summary>
    static Obj Will(Obj s) => s.Str("do") switch
    {
        "scan" => new Obj("do", "scan"), "notify" or "mem" => Rules.Step(s, false), "svc" => s.Str("act", "start") == "start" ? Rules.Step(new Obj("do", "svc", "name", s["name"], "act", "start"), false) : null, "app" => s.Str("act") == "start" ? Rules.Step(s, false) : null, "prog" => s.Str("act") is "eco.on" or "priority" or "cpu" ? Rules.Step(s, false) : null, _ => null
    };
    static Obj One(Obj o)
    {
        var st = Rows(o.List("steps")).Select(Will).ToList(); if (st.Count is 0 or > 6 || st.Contains(null) || !Kinds.Contains(o.Str("kind"))) return null; var r = new Obj("id", U.Cut(o.Str("id", ""), 40), "name", U.Clean(o.Str("name"), 60), "on", o.Bool("on"), "kind", o["kind"], "max", Math.Clamp(o.Int("max", 2), 1, 12), "steps", st.Cast<object>().ToList());
        switch (o.Str("kind"))
        {
            case "disk": if (U.Clean(o.Str("vol"), 60) is not { Length: > 0 } v) return null; r["vol"] = v; r["gb"] = Math.Clamp(o.Int("gb", 20), 1, 1 << 20); break; case "temp": r["c"] = Math.Clamp(o.Int("c", 85), 40, 110); r["mins"] = Math.Clamp(o.Int("mins", 5), 0, 240); break; case "mem": r["pct"] = Math.Clamp(o.Int("pct", 90), 20, 100); r["mins"] = Math.Clamp(o.Int("mins", 5), 0, 240); break;
            case "proc": if (MemAuto.Exe(o.Str("exe", "")) is not { } e) return null; r["exe"] = e; break; case "svc": if (U.Clean(o.Str("svc"), 200) is not { Length: > 0 } s) return null; r["svc"] = s; break; case "up": r["days"] = Math.Clamp(o.Int("days", 7), 1, 60); break;
        }
        return r;
    }
    List<Obj> Promises() => S.List("promises")?.OfType<Obj>().ToList() ?? new();
    static string Text(Obj p) => p.Str("kind") switch { "disk" => L.S($"{p.Str("vol")} 에 {p["gb"]} GB 넘게 비워 두기", $"Keep more than {p["gb"]} GB free on {p.Str("vol")}"), "temp" => L.S($"CPU 와 그래픽이 {p["mins"]}분 넘게 {p["c"]}°C 를 넘지 않게", $"CPU and graphics never above {p["c"]} °C for {p["mins"]} min"), "mem" => L.S($"메모리를 {p["mins"]}분 넘게 {p["pct"]}% 이상 쓰지 않게", $"Memory never above {p["pct"]}% for {p["mins"]} min"), "proc" => L.S($"{p.Str("exe")} 늘 켜 두기", $"{p.Str("exe")} always running"), "svc" => L.S($"서비스 {p.Str("svc")} 늘 켜 두기", $"Service {p.Str("svc")} always running"), _ => L.S($"적어도 {p["days"]}일에 한 번은 다시 시작하기", $"Restart at least every {p["days"]} days") };
    string Say(Obj s) => s.Str("do") == "scan" ? L.S("비울 수 있는 찌꺼기 세어 보기 (지우지 않음)", "Measure junk that could be cleared (nothing is deleted)") : h.Rules.Say(s);

    // ── 만들고 고치기 ──
    public object KeepSet(Ctx c, Obj a)
    {
        Rules.May(c); var p = One(a) ?? throw new Fail("args", L.S("약속의 내용이나 할 일이 맞지 않습니다. 약속은 파일을 지우거나 프로그램을 끝낼 수 없습니다.", "The promise or its steps are not valid. A promise cannot delete files or end programs.")); if (p.Str("name").Length == 0) p["name"] = U.Cut(Text(p), 60); var st = Rows(p.List("steps")); foreach (var s in st) if (s.Str("do") is "app" or "prog") Rules.Allowed(c, s); if (p.Bool("on") && st.Any(x => x.Str("do") is not ("notify" or "scan"))) Ops.Sure(c, a);
        var l = Promises(); if (p.Str("id").Length == 0) { if (l.Count >= 50) throw new Fail("args", "50"); p["id"] = U.B64(U.Rand(6)); l.Add(p); } else { int i = l.FindIndex(x => x.Str("id") == p.Str("id")); if (i < 0) throw new Fail("gone", L.S("이미 지운 것입니다.", "It was already deleted.")); l[i] = p; } lock (_lk) _st.Remove(p.Str("id")); Set("promises", l.Cast<object>().ToList()); h.Fire("auto", new Obj("changed", true)); return new Obj("id", p["id"]);
    }
    public object KeepDel(Ctx c, string id) { Rules.May(c); var l = Promises(); if (l.RemoveAll(x => x.Str("id") == id) == 0) throw new Fail("gone", L.S("그 약속이 없습니다.", "No such promise.")); lock (_lk) _st.Remove(id); Set("promises", l.Cast<object>().ToList()); Save(); return new Obj("ok", true); }
    /// <summary>켜기는 '자동화' 권한, 끄기는 관리자면 누구나</summary>
    public object KeepOn(Ctx c, Obj a) { bool on = a.Bool("on"); var l = Promises(); var p = l.FirstOrDefault(x => x.Str("id") == a.Str("id")) ?? throw new Fail("gone", L.S("그 약속이 없습니다.", "No such promise.")); if (on) { Rules.May(c); foreach (var s in Rows(p.List("steps"))) if (s.Str("do") is "app" or "prog") Rules.Allowed(c, s); Ops.Sure(c, a); } p["on"] = on; lock (_lk) _st.Remove(p.Str("id")); Set("promises", l.Cast<object>().ToList()); return new Obj("ok", true); }
    public object KeepList(Ctx c) => new Obj("can", Rules.Can(c), "on", h.Cfg.IsOn("auto"), "rehearse", Lab("rehearse"), "items", Promises().Select(p =>
    {
        var o = Copy(p); o["say"] = Text(p); o["steps"] = Rows(p.List("steps")).Select(s => { var q = Copy(s); q["say"] = Say(s); return (object)q; }).ToList(); lock (_lk) if (p.Bool("on") && _st.TryGetValue(p.Str("id"), out var k)) { o["ok"] = k.Ok; o["since"] = k.Since; o["at"] = k.At; o["now"] = Value(p, k.Val); if (k.Rest > Now) o["rest"] = k.Rest; o["broke30"] = k.Broke.Count(t => t > Now - 30 * 86400L); if (_acts.LastOrDefault(x => x.Str("id") == k.Act) is { } x) o["last"] = Shown(x); }
        return (object)o;
    }).ToList());
    static string Value(Obj p, double v) => p.Str("kind") switch { _ when double.IsNaN(v) => L.S("아직 재지 못함", "not measured yet"), "disk" => L.S($"지금 {v:0.#} GB 남음", $"{v:0.#} GB free now"), "temp" => L.S($"지금 {v:0}°C", $"{v:0} °C now"), "mem" => L.S($"지금 {v:0}%", $"{v:0}% now"), "up" => L.S($"켜진 지 {v:0.#}일", $"up for {v:0.#} days"), _ => v > 0 ? L.S("지금 켜져 있음", "running now") : L.S("지금 꺼져 있음", "not running now") };

    // ── 지켜보기 ──
    sealed class Keeping
    {
        public bool? Ok; public long Since, At, Rest, Hold, NextTry; public double Val = double.NaN; public List<long> Broke = new(), Runs = new(); public string Act; public int Vain;
        public Obj ToObj(string id) => new("id", id, "ok", Ok, "since", Since, "at", At, "rest", Rest, "broke", Broke.TakeLast(100).Select(x => (object)x).ToList(), "runs", Runs.Select(x => (object)x).ToList(), "act", Act, "vain", Vain, "next", NextTry); static List<long> Ls(Obj o, string k) => (o.List(k) ?? new()).Select(Convert.ToInt64).ToList();
        public static Keeping From(Obj o) => new() { Ok = o["ok"] as bool?, Since = o.Long("since"), At = o.Long("at"), Rest = o.Long("rest"), Broke = Ls(o, "broke"), Runs = Ls(o, "runs"), Act = o.Str("act"), Vain = o.Int("vain"), NextTry = o.Long("next") };
    }
    readonly Dictionary<string, Keeping> _st = new(); static int Mins(int m) => m * (Fake != null ? 1 : 60);
    /// <summary>지금 값과 한도 안인지. 잴 수 없으면 null. 한 번 깨지면 조금 넉넉해져야 다시 지켜진 것으로 봄</summary>
    (bool? ok, double val) Measure(Obj p, Obj st, bool wasBad)
    {
        switch (p.Str("kind"))
        {
            case "disk": { var v = Volumes().FirstOrDefault(x => x.Str("id") == p.Str("vol")); if (v == null) return (null, double.NaN); double g = v.Long("free") / (double)(1L << 30), lim = p.Int("gb"); return (g >= (wasBad ? lim + Math.Min(2, lim * 0.05) : lim), g); }
            case "temp": { if (Fake != null && File.Exists(Path.Combine(Fake, "stats.json"))) st = Json.ParseObj(File.ReadAllText(Path.Combine(Fake, "stats.json"))); double t = Math.Max(st.Sub("cpu")?.Num("temp") ?? 0, (st["gpu"] as System.Collections.IEnumerable)?.OfType<Obj>().Select(x => x.Num("temp")).DefaultIfEmpty(0).Max() ?? 0); return t <= 0 ? (null, double.NaN) : (t <= p.Int("c") - (wasBad ? 3 : 0), t); }
            case "mem": { var m = st.Sub("mem"); return m == null ? (null, double.NaN) : (m.Num("pct") <= p.Int("pct") - (wasBad ? 3 : 0), m.Num("pct")); }
            case "proc": { bool on = (Fake != null ? Rows(Read("proc.list")) : h.Col.Procs()).Any(x => x.Str("name", "").Equals(p.Str("exe"), StringComparison.OrdinalIgnoreCase)); return (on, on ? 1 : 0); }
            case "svc": { var s = (Fake != null ? Rows(Read("svc.list")) : App.Win ? Win.WServices.List(false) : Lin.LServices.List()).FirstOrDefault(x => x.Str("name", "").Equals(p.Str("svc"), StringComparison.OrdinalIgnoreCase)); if (s == null) return (null, double.NaN); bool on = s.Str("state") != "stopped"; return (on, on ? 1 : 0); }
            default: { double d = (Now - h.PLog.Boot) / 86400.0; return (d <= p.Int("days"), d); }
        }
    }
    /// <summary>깨짐으로 보기까지 이어져야 하는 시간: 서비스 · 프로그램은 다시 켜는 중일 수 있어 30초</summary>
    static int Grace(Obj p) => p.Str("kind") switch { "temp" or "mem" => Mins(p.Int("mins")), "proc" or "svc" => Fake != null ? 1 : 30, _ => 0 };
    void Keep(Obj st)
    {
        foreach (var p in Promises().Where(x => x.Bool("on")))
        {
            var id = p.Str("id"); Keeping k; lock (_lk) if (!_st.TryGetValue(id, out k)) _st[id] = k = new(); var (ok, val) = Measure(p, st, k.Ok == false); long now = Now; k.Val = val; k.At = now; if (ok == null) continue;
            if (ok == true) { k.Hold = 0; if (k.Ok != true) { bool back = k.Ok == false; k.Ok = true; k.Since = now; k.Vain = 0; k.NextTry = 0; Save(); if (back) { h.Rules.Note(new Obj("t", now, "kind", "promise", "id", id, "name", p["name"], "why", L.S("다시 지켜짐: ", "Kept again: ") + Value(p, val), "ok", true, "steps", new List<object>())); } h.Fire("auto", new Obj("promise", id)); } continue; }
            if (k.Hold == 0) k.Hold = now; if (now - k.Hold < Grace(p)) continue; bool first = k.Ok != false; if (first) { k.Ok = false; k.Since = now; k.Broke.Add(now); k.Broke.RemoveAll(t => t < now - 400 * 86400L); }
            if (!first && (now < k.NextTry || k.Vain >= 6)) continue; k.Runs.RemoveAll(t => now - t >= 3600); if (k.Runs.Count >= p.Int("max", 2)) { if (k.Rest <= now) { k.Rest = k.Runs[0] + 3600; h.Rules.Note(new Obj("t", now, "kind", "rest", "id", id, "name", p["name"], "why", L.S($"한 시간에 {p.Int("max")}번을 채워 쉽니다", $"Resting after {p.Int("max")} times in an hour"), "ok", false, "steps", new List<object>())); Save(); h.Fire("auto", new Obj("promise", id)); } k.NextTry = k.Rest; continue; }
            k.Runs.Add(now); k.Vain++; k.NextTry = now + (Fake != null ? 3 : Math.Max(600, 3600 / p.Int("max", 2))); Mend(p, k, val, first); Save(); h.Fire("auto", new Obj("promise", id));
        }
    }
    void Mend(Obj p, Keeping k, double val, bool first)
    {
        var did = new List<object>(); var back = new List<object>(); var log = new List<object>(); bool all = true; string extra = "", by = L.S("약속: ", "Promise: ") + p.Str("name"); Obj tell = null; foreach (var s in Rows(p.List("steps")))
        {
            if (s.Str("do") == "notify") { if (first) tell = s; continue; } var o = new Obj("say", Say(s)); log.Add(o); try
            {
                if (s.Str("do") == "scan") { if (!first) { o["state"] = "skip"; continue; } long n = Junk(); extra = L.S($" 지울 수 있는 찌꺼기가 {U.Size(n)} 있습니다. 정리 화면에서 골라 지우세요.", $" {U.Size(n)} of junk could be cleared. Choose what to delete on the clean-up page."); o["state"] = "ok"; o["note"] = U.Size(n); continue; }
                if (s.Str("do") == "svc") { Own("svc.act", new Obj("name", s["name"], "act", "start")); back.Add(new Obj("op", "svc.act", "args", new Obj("name", s["name"], "act", "stop"), "say", L.S($"서비스 {s.Str("name")} 중지", $"Stop the service {s.Str("name")}"))); o["state"] = "ok"; did.Add(Say(s)); continue; }
                string note = null; bool already = false; Obj un = null; if (Fake != null) { Faked("step", s); un = new Obj("do", "prog", "name", s.Str("name", "x.exe"), "act", "eco.off"); } else (note, already, un) = h.Rules.Do1(s, by); o["state"] = already ? "same" : "ok"; if (note != null) o["note"] = note; if (!already) { did.Add(Say(s) + (note == null ? "" : " (" + note + ")")); if (un != null) back.Add(new Obj("step", un)); }
            }
            catch (Exception ex) { all = false; o["state"] = "bad"; o["note"] = U.Clean(ex.GetBaseException().Message, 200); }
        }
        var why = L.S("지켜지지 않음: ", "Not kept: ") + Value(p, val); if (did.Count > 0) k.Act = Noted("promise", p.Str("name"), L.S("약속", "Promise"), did, back, all).Str("id"); if (tell != null) { log.Add(new Obj("say", L.S("알리기", "Notify"), "state", "ok")); h.Alerts?.Now("promise:" + p.Str("id") + ":" + Now, "warn", tell.Str("text", "").Length > 0 ? tell.Str("text") : L.S($"약속이 깨졌습니다: {p.Str("name")}", $"A promise was broken: {p.Str("name")}"), why + "." + extra + (did.Count > 0 ? L.S(" 한 일: ", " Done: ") + string.Join(", ", did) : ""), "auto/promise"); }
        h.Rules.Note(new Obj("t", Now, "kind", "promise", "id", p["id"], "name", p["name"], "why", why, "ok", all, "steps", log)); h.Audit?.Add(L.S("약속", "Promise"), "", "", "promise.act", p.Str("name"), all);
    }
    /// <summary>찌꺼기 세기: 지우지 않고 크기만. 많아야 2분</summary>
    long Junk() { if (Fake != null) { Faked("clean.junk", new()); return 6L << 30; } var j = (Obj)Ops.Self(h, "clean.junk", new()); for (int i = 0; i < 240; i++) { j = (Obj)Ops.Self(h, "job.get", new Obj("id", j["id"])); if (j.Bool("done")) break; Thread.Sleep(500); } if (!j.Bool("done")) { Ops.Self(h, "job.stop", new Obj("id", j["id"])); throw new Fail("timeout", L.S("너무 오래 걸려 그만두었습니다.", "It took too long.")); } return Rows(j.Sub("result")?["cats"]).Where(x => x.Bool("on")).Sum(x => x.Long("size")); }
}
