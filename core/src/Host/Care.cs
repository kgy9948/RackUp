// 돌보기: 오늘의 PC(짧은 하루 보고) · 바로 고침(무엇을 할지 보여 주고, 되돌리기) · 전후 비교 · 약속(스스로 지키는 한도) · 고장 예보(실험).
//  새로 할 수 있는 일은 하나도 없음: 모두 이미 있는 좁은 op 로만 하고, 역할 · 모듈 · 보호 규칙도 거기서 그대로 검사함.
//  파일을 지우거나 프로그램을 끝내는 일은 여기서 스스로 하지 않음 (그런 것은 고를 수 있는 화면으로 안내만).
//  저절로 하는 일은 모두 한 시간에 몇 번까지, 되돌리기, 기록이 있음. 자료(care.json)는 이 PC 안에만.
using System.Globalization;

namespace RackUp;

public sealed partial class Care(Host h) : IDisposable
{
    static long Now => U.Now; static long Tick => Environment.TickCount64; readonly object _lk = new(); string P => Path.Combine(App.DataDir, "care.json"); Obj S => h.Cfg.Care;
    /// <summary>시험: 이 폴더의 파일을 진짜 PC 대신 읽고, 바꾸는 일은 적기만 함 (127.0.0.1 로 묶은 시험 호스트에서만)</summary>
    static readonly string Fake = Environment.GetEnvironmentVariable("RACKUP_BIND") == "127.0.0.1" ? Environment.GetEnvironmentVariable("RACKUP_TEST_CARE") : null;
    public static readonly Dictionary<string, (string ko, string en)> LabNames = new() { ["forecast"] = ("고장 예보", "Early signs"), ["rehearse"] = ("연습", "Rehearsal") };
    bool Lab(string k) => h.Cfg.Labs.Bool(k);
    static void NeedLab(Host h, string k) { if (!h.Cfg.Labs.Bool(k)) throw new Fail("labs_off", L.S($"설정 › LABS 에서 ‘{LabNames[k].ko}’를 켜면 쓸 수 있습니다.", $"Turn on “{LabNames[k].en}” in Settings › LABS to use this.")); }
    /// <summary>이 접속이 그 기능을 볼 수 있는지 (꺼 둔 기능을 이 화면으로 돌아 들어오지 못하게)</summary>
    bool See(Ctx c, string module, Role role = Role.View) => c.Role >= role && Modules.Here(module) && (c.Local || h.Cfg.IsOn(module));

    // ── 읽기 · 하기 (시험에서는 파일) ──
    object Read(string op, Obj a = null) { if (Fake != null) { var p = Path.Combine(Fake, op + ".json"); return File.Exists(p) ? Json.Parse(File.ReadAllText(p)) : new List<object>(); } return Ops.Self(h, op, a ?? new()); }
    static List<Obj> Rows(object o) => o is System.Collections.IEnumerable e and not string ? e.OfType<Obj>().ToList() : new();
    /// <summary>사람이 누른 일: 그 사람의 권한으로 다시 검사됨</summary>
    object Act(Ctx c, string op, Obj a) { if (Fake != null) { Faked(op, a); return new Obj("ok", true); } return Ops.Invoke(c, op, a); }
    /// <summary>약속이 스스로 하는 일</summary>
    object Own(string op, Obj a) { if (Fake != null) { Faked(op, a); return new Obj("ok", true); } return Ops.Self(h, op, a); }
    static void Faked(string op, Obj a) { if (File.Exists(Path.Combine(Fake, op + ".fail"))) throw new Fail("run", "fake failure"); File.AppendAllText(Path.Combine(Fake, "did.log"), op + " " + Json.Write(a) + "\n"); }

    // ── 날마다 적는 것: 드라이브마다 남은 양 · 디스크가 스스로 말하는 숫자 (400일) ──
    List<Obj> _days = new(); long _dayAt = -1L << 40; string _diskDay = ""; static string Day(long t) => DateTimeOffset.FromUnixTimeSeconds(t).LocalDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    static long DayStart(int back) => U.Unix(DateTime.SpecifyKind(DateTime.Today.AddDays(-back), DateTimeKind.Local));
    static readonly string[] DiskKeys = { "wear", "spare", "realloc", "pending", "errors", "hours" };
    void Record()
    {
        var d = Day(Now); var o = _days.LastOrDefault(); if (o?.Str("d") != d) { lock (_lk) { _days.Add(o = new Obj("d", d, "t", Now)); if (_days.Count > 400) _days.RemoveRange(0, _days.Count - 400); } }
        var free = new Obj(); var all = new Obj(); foreach (var v in Volumes(true)) if (v.Str("kind") == "fixed" && v.Long("total") > 0) { free[v.Str("id")] = v.Long("free"); all[v.Str("id")] = v.Long("total"); } lock (_lk) { o["t"] = Now; o["free"] = free; o["all"] = all; }
        if (_diskDay != d) { _diskDay = d; try { var l = new List<object>(); foreach (var x in Rows(Read("disk.physical")).Where(x => !x.Bool("usb"))) { var r = new Obj("id", x.Str("model", "?") + "#" + x["id"], "model", x["model"]); foreach (var k in DiskKeys) if (x.Has(k)) r[k] = x.Long(k); l.Add(r); } lock (_lk) o["disks"] = l; } catch (Exception ex) { Log.Write("care disks: " + ex.Message); } }
        Save();
    }
    List<Obj> _vols = new(); long _volAt = -1L << 40;
    List<Obj> Volumes(bool fresh = false) { if (!fresh && Tick - _volAt < 60000 && Fake == null) return _vols; _vols = Rows(Read("disk.volumes")).Where(v => v.Bool("ready", true)).ToList(); _volAt = Tick; return _vols; }

    // ── 저장 ──
    void Load()
    {
        Store.Read(P, t => { var o = Json.ParseObj(t); _st.Clear(); _days = Rows(o.List("days")); _acts = Rows(o.List("acts")); _hide = o.Strs("hide").ToHashSet(); _notes = Rows(o.List("notes")); _diskDay = _days.LastOrDefault(x => x.Has("disks"))?.Str("d") ?? ""; foreach (var x in Rows(o.List("keep"))) _st[x.Str("id", "")] = Keeping.From(x); });
    }
    void Save()
    {
        if (Demo.On) return; try { string t; lock (_lk) t = Json.Write(new Obj("v", 1, "days", _days, "acts", _acts, "hide", _hide.ToList(), "notes", _notes, "keep", _st.Select(x => x.Value.ToObj(x.Key)).ToList())); lock (P0) Store.Write(P, t); } catch (Exception ex) { Log.Write("care: " + ex.Message); }
    }
    static readonly object P0 = new();

    // ── 돌기: 수집기가 1 ~ 15초마다 부름. 무거운 것은 다른 줄기에서 하나씩 ──
    int _busy; long _snapDay;
    public void Start() { if (Demo.On) { Seed(); return; } Load(); }
    public void Look(Obj st)
    {
        if (Demo.On || h.PLog?.Going is not (null or "sleep")) return; if (BoxOn && h.Cfg.IsOn("care")) Box(st); bool keep = Promises().Any(x => x.Bool("on")) && h.Cfg.IsOn("auto"), day = Tick - _dayAt > (Fake != null ? 1000 : 600000); if (!keep && !day || Interlocked.Exchange(ref _busy, 1) == 1) return;
        _ = Task.Run(() => { try { if (day) { _dayAt = Tick; Record(); if (S.Bool("daily") && h.Cfg.IsOn("care")) Daily(); } if (keep) Keep(st); } catch (Exception ex) { Log.Write("care: " + ex.Message); } finally { Volatile.Write(ref _busy, 0); } });
    }
    public void Dispose() { for (int i = 0; i < 30 && (Volatile.Read(ref _busy) == 1 || Volatile.Read(ref _boxBusy) == 1); i++) Thread.Sleep(50); }

    // ── 설정 ──
    public static Obj Clean(Obj o) => new("promises", Rows(o.List("promises")).Select(One).Where(x => x?.Str("id", "").Length > 0).DistinctBy(x => x.Str("id")).Take(50).Cast<object>().ToList(), "daily", o.Bool("daily"), "box", o.Bool("box"), "doors", o.Bool("doors"));
    public void Set(string k, object v) { var o = Clean(S); o[k] = v; h.Cfg.Care = Clean(o); h.Cfg.Save(); h.Fire("care", new Obj("changed", true)); }

    // ── 한 일의 기록과 되돌리기 (바로 고침 · 약속이 함께 씀) ──
    List<Obj> _acts = new();
    /// <summary>back: [{op, args}] 또는 [{step}] (규칙의 할 일 모양). 비었으면 되돌릴 것이 없는 일</summary>
    Obj Noted(string kind, string title, string who, List<object> did, List<object> back, bool ok)
    {
        var o = new Obj("id", U.B64(U.Rand(6)), "t", Now, "kind", kind, "title", title, "who", who, "ok", ok, "did", did, "back", back); lock (_lk) { _acts.Add(o); if (_acts.Count > 300) _acts.RemoveRange(0, 100); } Save(); h.Fire("care", new Obj("log", true)); return o;
    }
    public object Acts(Ctx c, int max) { lock (_lk) return Enumerable.Reverse(_acts).Take(max).Select(x => (object)Shown(x)).ToList(); }
    static Obj Shown(Obj x) { var o = new Obj(); foreach (var kv in x) if (kv.Key != "back") o[kv.Key] = kv.Value; o["undo"] = !x.Has("undone") && x.List("back")?.Count > 0; return o; }
    public object Undo(Ctx c, Obj a)
    {
        Obj x; lock (_lk) x = _acts.FirstOrDefault(y => y.Str("id") == a.Str("id")); if (x == null) throw new Fail("gone", L.S("기록에 없는 일입니다.", "That is not in the history.")); if (x.Has("undone") || !(x.List("back")?.Count > 0)) throw new Fail("args", L.S("되돌릴 것이 없습니다.", "Nothing to undo."));
        var said = new List<object>(); var rest = new List<object>(); Exception last = null; foreach (var b in Rows(x.List("back")).AsEnumerable().Reverse()) try { if (b.Sub("step") is { } s) { Rules.Allowed(c, s); if (Fake != null) Faked("step", s); else h.Rules.Do1(s, c.Who); said.Add(h.Rules.Say(s)); } else { var v = Copy(b.Sub("args") ?? new()); v["confirm"] = true; Act(c, b.Str("op"), v); said.Add(b.Str("say")); } } catch (Exception ex) when (ex is Fail) { last = ex; rest.Insert(0, b); }
        if (said.Count == 0 && last != null) throw last; lock (_lk) { x["back"] = rest; if (rest.Count == 0) x["undone"] = Now; } Save(); _slowAt = -1L << 40; h.Fire("care", new Obj("log", true)); return new Obj("ok", last == null, "said", said, "why", last?.Message);
    }
    static Obj Copy(Obj r) { var o = new Obj(); foreach (var kv in r) o[kv.Key] = kv.Value; return o; }

    void Seed()
    {
        var r = new Random(11); long gb = 1L << 30; double c = 214, d = 317.4; for (int i = 0; i <= 60; i++)
        {
            if (i > 0) { c += 1.7 + (r.NextDouble() - .5) * 2.4; d += 3.9 + (r.NextDouble() - .5) * 5; } var t = DayStart(i) + 43200;
            _days.Insert(0, new Obj("d", Day(t), "t", t, "free", new Obj("C:", (long)(c * gb), "D:", (long)(d * gb)), "all", new Obj("C:", 931 * gb, "D:", (long)(3.64 * 1024 * gb)), "disks", new List<object> { new Obj("id", "Samsung SSD 990 PRO 1TB#0", "model", "Samsung SSD 990 PRO 1TB", "wear", i > 24 ? 5L : 6L, "spare", 100L, "errors", 0L, "hours", 6120L - i * 14), new Obj("id", "WDC WD40EFPX-68C6CN0#1", "model", "WDC WD40EFPX-68C6CN0", "realloc", i > 41 ? 2L : i > 17 ? 5L : 8L, "pending", 0L, "hours", 21480L - i * 20) }));
        }
        if (Promises().Count == 0) h.Cfg.Care = Clean(new Obj("promises", new List<object> { new Obj("id", "room", "name", L.S("C: 는 100 GB 넘게 비워 두기", "Keep 100 GB free on C:"), "on", true, "kind", "disk", "vol", "C:", "gb", 100, "max", 2, "steps", new List<object> { new Obj("do", "scan"), new Obj("do", "notify", "text", "") }), new Obj("id", "cool", "name", L.S("85도를 넘지 않게", "Stay under 85 °C"), "on", true, "kind", "temp", "c", 85, "mins", 5, "max", 2, "steps", new List<object> { new Obj("do", "prog", "name", "blender.exe", "act", "eco.on"), new Obj("do", "notify", "text", "") }), new Obj("id", "print", "name", L.S("인쇄는 늘 되게", "Printing always works"), "on", true, "kind", "svc", "svc", "Spooler", "max", 3, "steps", new List<object> { new Obj("do", "svc", "name", "Spooler", "act", "start") }), new Obj("id", "tidy", "name", L.S("열흘에 한 번은 다시 시작", "Restart every ten days"), "on", false, "kind", "up", "days", 10, "steps", new List<object> { new Obj("do", "notify", "text", "") }) }));
        long n = Now; _st["room"] = new Keeping { Ok = true, Since = n - 60 * 86400, At = n, Val = 214 }; _st["cool"] = new Keeping { Ok = true, Since = n - 9 * 86400, At = n, Val = 58, Broke = { n - 9 * 86400 - 700 } }; _st["print"] = new Keeping { Ok = false, Since = n - 1800, At = n, Val = 0, Rest = n + 1500, Broke = { n - 1800 } };
        _acts.Add(new Obj("id", "demo-a", "t", n - 9 * 86400 - 690, "kind", "promise", "title", L.S("85도를 넘지 않게", "Stay under 85 °C"), "who", L.S("약속", "Promise"), "ok", true, "did", new List<object> { L.S("blender.exe: 절전으로 돌리기 켬", "blender.exe: Efficiency mode on") }, "back", new List<object>()));
        _notes.Add(new Obj("id", "demo-n1", "t", n - 6 * 86400 + 900, "text", L.S("그래픽 드라이버를 새것으로 바꿈", "Installed a new graphics driver"), "who", "NAMU-PC")); _notes.Add(new Obj("id", "demo-n2", "t", n - 1500, "text", L.S("케이스 먼지를 털고 팬을 다시 꽂음", "Cleaned the case and reseated the fan"), "who", "Galaxy S26"));
        foreach (var (name, days) in new[] { (L.S("드라이버 바꾸기 전", "Before the driver update"), 6), (L.S("어제", "Yesterday"), 1) }) _demoSnaps.Add(DemoSnap(name, days));
    }
}
